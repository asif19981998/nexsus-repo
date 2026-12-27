using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Users;

public interface IUserService
{
    Task<List<UserListItemDto>> ListAsync(string? role, string? search, bool toReviewOnly = false);
    Task<UserDetailDto> GetAsync(long id);
    Task<UserDetailDto> CreateAsync(CreateUserRequest request);
    Task<UserDetailDto> UpdateAsync(long id, UpdateUserRequest request);
    Task<UserDetailDto> SetActiveAsync(long id, bool isActive);

    /// <summary>Changes what an administrator's account may do. An institution's account always does everything.</summary>
    Task<UserDetailDto> SetDutyAsync(long id, string? duty);
    Task ResetPasswordAsync(long id, string? newPassword);
    Task<List<RoleDto>> ListRolesAsync();
    Task<List<MentorOptionDto>> ListMentorsAsync();
}

/// <summary>
/// User administration. The role is chosen when the user is created and is not changed afterwards;
/// what each role may do lives in the RolePermission table.
/// </summary>
public sealed class UserService(
    UserManager<User> userManager, IUnitOfWork uow, ICurrentUserService me, IClock clock, IEmailService emails,
    IAccountRequestService requests) : IUserService
{
    public async Task<List<UserListItemDto>> ListAsync(string? role, string? search, bool toReviewOnly = false)
    {
        var rows = await uow.Users.ListAsync(string.IsNullOrWhiteSpace(role) || role == "all" ? null : role, search, toReviewOnly);
        return rows.Select(r => new UserListItemDto(
            r.User.Id, r.User.FullName, r.User.Email!, r.User.PhoneNumber, r.Role, r.User.IsActive, r.User.Designation,
            r.User.DepartmentId, r.User.Department?.Name, r.User.MainEducation()?.Institution, r.User.CreatedAt,
            r.Documents, r.DocumentsToReview, r.User.StudentProfile?.IdentityVerified, r.WaitingSince,
            r.User.InstitutionId, r.User.Institution?.Name, r.User.Duty?.ToString(), r.User.AwaitingApproval)).ToList();
    }

    public async Task<UserDetailDto> GetAsync(long id)
    {
        var r = await uow.Users.GetAsync(id) ?? throw new NotFoundException("User", id);
        return ToDetail(r.User, r.Role);
    }

    public async Task<UserDetailDto> CreateAsync(CreateUserRequest r)
    {
        var role = Roles.All.FirstOrDefault(x => string.Equals(x, r.Role, StringComparison.OrdinalIgnoreCase))
            ?? throw new BadRequestException($"Choose a role: {string.Join(", ", Roles.All)}.");
        var fullName = Required(r.FullName, "Full name");
        var email = Required(r.Email, "Email");
        var needsApproval = Roles.NeedApproval.Contains(role);
        if (needsApproval && !string.IsNullOrEmpty(r.Password))
            throw new BadRequestException("Leave the password out: the owner of this account chooses it once another person has approved the account.");
        if (!needsApproval && string.IsNullOrEmpty(r.Password)) throw new BadRequestException("Set an initial password.");
        if (await userManager.FindByEmailAsync(email) is not null) throw new ConflictException("A user with this email already exists.");
        await ValidateRoleFieldsAsync(role, r.DepartmentId, r.Student);
        var institutionId = await InstitutionForAsync(role, r.InstitutionId);
        if (institutionId is { } iid) await RequireOnlyAccountAsync(iid);
        Duty? duty = role == Roles.Admin ? Duties.Parse(role, r.Duty) : role == Roles.Institution ? Duty.Head : null;
        if (needsApproval) await requests.RequireApproverAsync(role, duty);

        var user = new User
        {
            FullName = fullName,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            PhoneNumber = Clean(r.Phone),
            Designation = Clean(r.Designation),
            DepartmentId = role == Roles.Mentor ? r.DepartmentId : null,
            InstitutionId = institutionId,
            Duty = duty,
            IsActive = !needsApproval,
            AwaitingApproval = needsApproval,
            CreatedAt = clock.UtcNow,
            CreatedById = me.UserId,
        };

        var created = needsApproval ? await userManager.CreateAsync(user) : await userManager.CreateAsync(user, r.Password!);
        if (!created.Succeeded) throw new BadRequestException(string.Join(" ", created.Errors.Select(e => e.Description)));
        var added = await userManager.AddToRoleAsync(user, role);
        if (!added.Succeeded) throw new BadRequestException(string.Join(" ", added.Errors.Select(e => e.Description)));

        if (role == Roles.Student)
        {
            await uow.StudentProfiles.AddAsync(new StudentProfile { UserId = user.Id, IdentityVerified = r.Student!.IdentityVerified });
            if (MainFrom(r.Student, null) is { } main)
            {
                main.UserId = user.Id;
                await uow.Educations.AddAsync(main);
            }
        }

        string? passwordLink = null;
        if (needsApproval) passwordLink = await requests.SubmitAsync(user, role);
        else await QueueWelcomeEmailAsync(user, role, r.Password!);
        await uow.SaveChangesAsync();
        return await GetAsync(user.Id) with { PasswordLink = passwordLink };
    }

    public async Task<UserDetailDto> UpdateAsync(long id, UpdateUserRequest r)
    {
        var user = await uow.Users.GetTrackedWithProfileAsync(id) ?? throw new NotFoundException("User", id);
        var role = await uow.Users.GetRoleNameAsync(id);
        var fullName = Required(r.FullName, "Full name");
        var email = Required(r.Email, "Email");
        await ValidateRoleFieldsAsync(role, r.DepartmentId, r.Student);

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            // Its password links go to this address, so changing it would hand an approved account to someone else.
            if (Roles.NeedApproval.Contains(role))
                throw new BadRequestException("The email of an administrator's or institution's account cannot be changed. Create an account for the new address and deactivate this one.");
            var other = await userManager.FindByEmailAsync(email);
            if (other is not null && other.Id != id) throw new ConflictException("A user with this email already exists.");
            await userManager.SetEmailAsync(user, email);
            await userManager.SetUserNameAsync(user, email);
            user.EmailConfirmed = true;
        }

        user.FullName = fullName;
        user.PhoneNumber = Clean(r.Phone);
        user.Designation = Clean(r.Designation);
        user.DepartmentId = role == Roles.Mentor ? r.DepartmentId : null;
        var oldInstitutionId = user.InstitutionId;
        if (role == Roles.Institution)
        {
            user.InstitutionId = await InstitutionForAsync(role, r.InstitutionId);
            if (user.InstitutionId != oldInstitutionId && (user.IsActive || user.AwaitingApproval)) await RequireOnlyAccountAsync(user.InstitutionId!.Value, id);
        }
        user.LastModifiedAt = clock.UtcNow;
        user.LastModifiedById = me.UserId;

        if (role == Roles.Student)
        {
            user.StudentProfile ??= new StudentProfile { UserId = user.Id };
            user.StudentProfile.IdentityVerified = r.Student!.IdentityVerified;
            // The administrator may correct the main education line at any time, even while it is locked for the student.
            var current = user.MainEducation();
            if (MainFrom(r.Student, current) is { } main && current is null) user.Educations.Add(main);
        }

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded) throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await uow.SaveChangesAsync();
        if (oldInstitutionId != user.InstitutionId)
        {
            if (oldInstitutionId is { } before) await uow.Documents.RerouteWaitingAsync(institutionId: before);
            if (user.InstitutionId is { } after) await uow.Documents.RerouteWaitingAsync(institutionId: after);
        }
        return await GetAsync(id);
    }

    public async Task<UserDetailDto> SetActiveAsync(long id, bool isActive)
    {
        if (id == me.UserId && !isActive) throw new BadRequestException("You cannot deactivate your own account.");
        var user = await uow.Users.GetTrackedWithProfileAsync(id) ?? throw new NotFoundException("User", id);
        if (user.AwaitingApproval) throw new ConflictException("This account is waiting for approval. Approve or reject it instead.");
        if (isActive && !user.IsActive && user.InstitutionId is { } institutionId) await RequireOnlyAccountAsync(institutionId, id);
        user.IsActive = isActive;
        user.LastModifiedAt = clock.UtcNow;
        user.LastModifiedById = me.UserId;
        await uow.SaveChangesAsync();
        // An institution with no active account left hands its waiting files back to the Commission, and back again.
        if (user.InstitutionId is { } iid) await uow.Documents.RerouteWaitingAsync(institutionId: iid);
        return await GetAsync(id);
    }

    public async Task<UserDetailDto> SetDutyAsync(long id, string? duty)
    {
        var user = await uow.Users.GetTrackedWithProfileAsync(id) ?? throw new NotFoundException("User", id);
        if (await uow.Users.GetRoleNameAsync(id) != Roles.Admin)
            throw new BadRequestException("Only an administrator's account has a duty to change.");
        var next = Duties.Parse(Roles.Admin, duty);
        // Only a head comes here, so one active head always stays.
        if (id == me.UserId) throw new BadRequestException("You cannot change your own duty. Ask another head of office.");
        if (user.Duty == next) return await GetAsync(id);
        user.Duty = next;
        user.LastModifiedAt = clock.UtcNow;
        user.LastModifiedById = me.UserId;
        await uow.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task ResetPasswordAsync(long id, string? newPassword)
    {
        if (string.IsNullOrEmpty(newPassword)) throw new BadRequestException("Enter the new password.");
        if (Roles.NeedApproval.Contains(await uow.Users.GetRoleNameAsync(id)))
            throw new BadRequestException("Only its owner chooses the password of an administrator's or institution's account. Send them a password link instead.");
        var user = await userManager.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture)) ?? throw new NotFoundException("User", id);
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded) throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await uow.SaveChangesAsync();
    }

    public async Task<List<RoleDto>> ListRolesAsync()
    {
        var roles = await uow.Users.ListRolesAsync();
        return roles.Select(r => new RoleDto(r.Id, r.Name!, r.Description)).ToList();
    }

    public async Task<List<MentorOptionDto>> ListMentorsAsync()
    {
        var mentors = await uow.Users.ListMentorsAsync();
        return mentors.Select(m => new MentorOptionDto(m.Id, m.FullName, m.Designation, m.DepartmentId, m.Department?.Name)).ToList();
    }

    // ---------- helpers ----------

    /// <summary>The institution an Institution account must have; null for every other role.</summary>
    private async Task<long?> InstitutionForAsync(string? role, long? institutionId)
    {
        if (role != Roles.Institution) return null;
        var institution = institutionId is { } id ? await uow.Universities.GetByIdAsync(id) : null;
        if (institution is null || !institution.IsActive) throw new BadRequestException("Choose the institution this account works for.");
        return institution.Id;
    }

    /// <summary>An institution has one account, active or waiting for approval. A new one can come once the old one is deactivated.</summary>
    /// <param name="exceptId">The account itself, when it exists already.</param>
    private async Task RequireOnlyAccountAsync(long institutionId, long? exceptId = null)
    {
        var other = (await uow.Users.ListInstitutionAccountsAsync(institutionId)).FirstOrDefault(a => a.Id != exceptId && (a.IsActive || a.AwaitingApproval));
        if (other is null) return;
        throw new ConflictException(other.AwaitingApproval
            ? $"An institution has one account, and {other.Email} is already waiting for approval. Reject or withdraw it first."
            : $"An institution has one account, and this one already has {other.Email}. Deactivate it on the Users page first.");
    }

    /// <summary>Sign-in details for an account the administrator made. Sensitive: the body is removed once it is sent.</summary>
    private async Task QueueWelcomeEmailAsync(User user, string role, string password)
    {
        // An institution adds its own students; every other account is made by the Commission.
        var creator = me.UserId is { } id && await uow.Users.GetInstitutionIdAsync(id) is { } iid
            ? (await uow.Universities.GetByIdAsync(iid))?.Name ?? "UGC" : "UGC";
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");
        var details = $"""
            <table style="margin:8px 0 16px;border-collapse:collapse">
              <tr><td style="padding:4px 12px 4px 0;color:#64748b">Role</td><td style="padding:4px 0"><b>{E(role)}</b></td></tr>
              <tr><td style="padding:4px 12px 4px 0;color:#64748b">Email</td><td style="padding:4px 0"><b>{E(user.Email)}</b></td></tr>
              <tr><td style="padding:4px 12px 4px 0;color:#64748b">Password</td><td style="padding:4px 0"><b>{E(password)}</b></td></tr>
            </table>
            """;
        var body = emails.Render(user.FullName, "Your Nexus account is ready",
            $"{creator} created an account for you on Nexus. Sign in with the details below. To choose your own password, use \"Forgot password\" on the sign-in page.",
            emails.AppUrl("/login"), "Sign in", details);
        await emails.QueueAsync(user.Email!, user.FullName, user.Id, "Your Nexus account is ready", body, sensitive: true);
    }

    private async Task ValidateRoleFieldsAsync(string? role, long? departmentId, StudentProfileRequest? student)
    {
        if (role == Roles.Mentor)
        {
            var departments = await uow.Setup.GetDepartmentsAsync(activeOnly: true);
            if (departments.All(d => d.Id != departmentId)) throw new BadRequestException("Choose the mentor's department.");
        }
        if (role == Roles.Student)
        {
            if (student is null) throw new BadRequestException("Enter the student's academic details.");
            if (!string.IsNullOrWhiteSpace(student.Level) && !Enum.TryParse<AcademicLevel>(student.Level, true, out _))
                throw new BadRequestException("Level must be Undergraduate or Postgraduate.");
            if (student.CurrentYear is < 1 or > 6) throw new BadRequestException("Year of study must be 1–6.");
            if (!string.IsNullOrWhiteSpace(student.GraduationMonth) && ParseMonth(student.GraduationMonth) is null)
                throw new BadRequestException("Graduation month must look like 2026-06.");
        }
    }

    /// <summary>
    /// The user form's academic fields written to the main education line: <paramref name="main"/> when there is one,
    /// otherwise a new line. Null when the form leaves the university empty, so nothing is created.
    /// </summary>
    private Education? MainFrom(StudentProfileRequest s, Education? main)
    {
        var university = Clean(s.University);
        if (university is null) return null;
        var postgraduate = Enum.TryParse<AcademicLevel>(s.Level, true, out var level) && level == AcademicLevel.Postgraduate;
        var e = main ?? new Education { Institution = university, IsMain = true };
        e.Level = postgraduate ? (e.Level >= EducationLevel.Master ? e.Level : EducationLevel.Master) : EducationLevel.Bachelor;
        e.Institution = university;
        e.Programme = Clean(s.Programme);
        e.ResultMonth = ParseMonth(s.GraduationMonth);
        var finished = s.CurrentYear is null && e.ResultMonth is { } m && m <= AcademicRules.MonthOf(clock.Today);
        e.Status = finished ? EducationStatus.Completed : EducationStatus.Studying;
        e.CurrentYear = finished ? null : s.CurrentYear;
        return e;
    }

    private static DateOnly? ParseMonth(string? value) =>
        DateOnly.TryParseExact(value?.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new BadRequestException($"{field} is required.") : value.Trim();

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The user form's academic fields, read from the main education line.</summary>
    private static StudentProfileDto StudentDto(StudentProfile s, Education? main) =>
        new(main?.Institution, main?.Programme,
            (main?.Level >= EducationLevel.Master ? AcademicLevel.Postgraduate : AcademicLevel.Undergraduate).ToString(),
            main?.Status == EducationStatus.Studying ? main.CurrentYear : null,
            main?.ResultMonth?.ToString("yyyy-MM"), s.IdentityVerified);

    private static UserDetailDto ToDetail(User u, string? role) =>
        new(u.Id, u.FullName, u.Email!, u.PhoneNumber, role, u.IsActive, u.Designation, u.DepartmentId, u.Department?.Name,
            u.StudentProfile is { } s ? StudentDto(s, u.MainEducation()) : null,
            u.CreatedAt, u.InstitutionId, u.Institution?.Name, u.AwaitingApproval);
}
