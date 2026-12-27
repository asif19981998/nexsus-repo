using System.Globalization;
using System.Net.Mail;
using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Institutions;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Documents;
using Nexus.Application.Services.Users;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Institutions;

public interface IInstitutionStudentService
{
    Task<InstitutionStudentListDto> ListAsync(string? search);
    Task<InstitutionStudentDto> GetAsync(long studentId);

    /// <summary>Makes the student account and its main education line. Both or neither are saved.</summary>
    Task<InstitutionStudentDto> CreateAsync(CreateInstitutionStudentRequest request);

    Task<InstitutionStudentDto> AddEducationAsync(long studentId, EducationRequest request);
    Task<InstitutionStudentDto> UpdateEducationAsync(long studentId, long educationId, EducationRequest request);
    Task<InstitutionStudentDto> DeleteEducationAsync(long studentId, long educationId);

    /// <summary>Adds a document for the student, verified at once.</summary>
    Task<InstitutionStudentDto> UploadDocumentAsync(long studentId, long documentTypeId, IncomingFile file);
}

/// <summary>
/// What an Institution account does for its own students, instead of the student signing up and filling everything in.
/// A student is the institution's own when their main education line is there; anyone else's looks like a missing one.
/// </summary>
public sealed class InstitutionStudentService(
    IUnitOfWork uow, ICurrentUserService me, IUserService users, IProfileService profiles, IDocumentService documents,
    IRequirementService requirements) : IInstitutionStudentService
{
    public async Task<InstitutionStudentListDto> ListAsync(string? search)
    {
        var institution = await MyInstitutionAsync();
        var rows = await uow.Users.ListStudentsOfInstitutionAsync(institution.Id, search);
        var ids = rows.Select(r => r.User.Id).ToList();
        var internships = CurrentByStudent(await uow.Applications.ListRefsForStudentsAsync(ids));
        var softSkills = CurrentByStudent(await uow.SoftSkillApplications.ListRefsForStudentsAsync(ids));
        return new InstitutionStudentListDto(institution.Id, institution.Name, rows.Select(r =>
        {
            var main = r.User.MainEducation();
            return new InstitutionStudentListItemDto(
                r.User.Id, r.User.FullName, r.User.Email!, r.User.PhoneNumber, r.User.IsActive,
                main?.Programme, main?.Level.ToString(), main?.Status.ToString(), main?.CurrentYear,
                main?.ResultMonth?.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                r.User.StudentProfile?.IdentityVerified == true, r.Documents, r.Verified, r.Waiting, r.User.CreatedAt,
                internships.GetValueOrDefault(r.User.Id), softSkills.GetValueOrDefault(r.User.Id));
        }).ToList());
    }

    public async Task<InstitutionStudentDto> GetAsync(long studentId) => await BuildAsync(studentId, await MineAsync(studentId));

    public async Task<InstitutionStudentDto> CreateAsync(CreateInstitutionStudentRequest r)
    {
        var institution = await MyInstitutionAsync();
        var fullName = r.FullName?.Trim();
        if (string.IsNullOrEmpty(fullName)) throw new BadRequestException("Enter the student's full name.");
        if (fullName.Length > 150) throw new BadRequestException("Full name can be at most 150 characters.");
        var email = r.Email?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 256 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || !email.Contains('.'))
            throw new BadRequestException("Enter a valid email address.");
        var phone = AuthService.NormalizePhone(r.Phone) ?? throw new BadRequestException("Enter a valid Bangladeshi mobile number, e.g. 01712345678.");
        if (await uow.Users.PhoneExistsAsync(phone)) throw new ConflictException("An account with this mobile number already exists.");
        if (r.Education is null) throw new BadRequestException("Enter the student's education at your institution.");
        if (!Enum.TryParse<Domain.Enums.EducationLevel>(r.Education.Level, true, out var level) || !Education.IsTertiary(level))
            throw new BadRequestException("The student's education here must be a bachelor's degree or higher.");

        await using var tx = await uow.BeginTransactionAsync();
        var user = await users.CreateAsync(new CreateUserRequest
        {
            FullName = fullName, Email = email, Phone = phone, Password = r.Password, Role = Roles.Student, Student = new StudentProfileRequest(),
        });
        await profiles.AddEducationForAsync(user.Id, AtInstitution(r.Education, institution));
        await tx.CommitAsync();
        return await BuildAsync(user.Id, institution);
    }

    public async Task<InstitutionStudentDto> AddEducationAsync(long studentId, EducationRequest r)
    {
        var institution = await MineAsync(studentId);
        await profiles.AddEducationForAsync(studentId, r.IsMain ? AtInstitution(r, institution) : r);
        return await BuildAsync(studentId, institution);
    }

    public async Task<InstitutionStudentDto> UpdateEducationAsync(long studentId, long educationId, EducationRequest r)
    {
        var institution = await MineAsync(studentId);
        // The main line stays at this institution: moving it would hand the student to another one.
        await profiles.UpdateEducationForAsync(studentId, educationId, await IsMainAsync(studentId, educationId) ? AtInstitution(r, institution) : r);
        return await BuildAsync(studentId, institution);
    }

    public async Task<InstitutionStudentDto> DeleteEducationAsync(long studentId, long educationId)
    {
        var institution = await MineAsync(studentId);
        if (await IsMainAsync(studentId, educationId)) throw new BadRequestException("The main education line shows the student is yours, so it cannot be removed. Edit it instead.");
        await profiles.DeleteEducationForAsync(studentId, educationId);
        return await BuildAsync(studentId, institution);
    }

    public async Task<InstitutionStudentDto> UploadDocumentAsync(long studentId, long documentTypeId, IncomingFile file)
    {
        var institution = await MineAsync(studentId);
        await documents.UploadForStudentAsync(studentId, documentTypeId, file);
        return await BuildAsync(studentId, institution);
    }

    // ---------- helpers ----------

    /// <summary>Each student's latest application that was not rejected, withdrawn or terminated.</summary>
    private static Dictionary<long, StudentProgrammeDto> CurrentByStudent(IEnumerable<ApplicationRef> applications) =>
        applications
            .Where(a => a.Status is not (ApplicationStatus.Rejected or ApplicationStatus.Withdrawn or ApplicationStatus.Terminated))
            .GroupBy(a => a.StudentId)
            .Select(g => g.MaxBy(a => a.Id)!)
            .ToDictionary(a => a.StudentId, a => new StudentProgrammeDto(a.BatchName, a.Status.Label()));

    private Task<University> MyInstitutionAsync() => InstitutionOfAsync(uow, me);

    /// <summary>The active institution the signed-in account belongs to.</summary>
    internal static async Task<University> InstitutionOfAsync(IUnitOfWork uow, ICurrentUserService me)
    {
        var institution = await uow.Users.GetInstitutionIdAsync(me.RequireUserId()) is { } id ? await uow.Universities.GetByIdAsync(id) : null;
        return institution is { IsActive: true } ? institution
            : throw new ForbiddenException("This account is not linked to an active institution. Ask the Commission to set it.");
    }

    /// <summary>The caller's institution, after checking the student is one of its own.</summary>
    private async Task<University> MineAsync(long studentId)
    {
        var institution = await MyInstitutionAsync();
        if (!await uow.Users.IsStudentOfInstitutionAsync(studentId, institution.Id)) throw new NotFoundException("Student", studentId);
        return institution;
    }

    private Task<bool> IsMainAsync(long studentId, long educationId) =>
        uow.Educations.AnyAsync(e => e.Id == educationId && e.UserId == studentId && e.IsMain);

    private static EducationRequest AtInstitution(EducationRequest r, University institution)
    {
        r.UniversityId = institution.Id;
        r.IsMain = true;
        return r;
    }

    private async Task<InstitutionStudentDto> BuildAsync(long studentId, University institution)
    {
        var p = await profiles.GetForAsync(studentId);
        var docs = (await uow.Documents.ListCurrentForUserAsync(studentId)).Select(DocumentService.ToDto).ToList();
        ModuleChecklistDto[] checklists =
            [await requirements.GetChecklistAsync(Modules.Internship, studentId), await requirements.GetChecklistAsync(Modules.SoftSkill, studentId)];
        return new InstitutionStudentDto(studentId, p.FullName, p.Email, p.Phone, institution.Name, p.IdentityVerified == true, p.MainLocked,
            p.Educations, docs, checklists);
    }
}
