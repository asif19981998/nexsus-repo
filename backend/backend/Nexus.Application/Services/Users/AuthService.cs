using System.Globalization;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Users;

public sealed record IssuedToken(string Token, DateTime ExpiresAt);

/// <summary>Signs a JWT for a user. Implemented in Infrastructure.</summary>
public interface ITokenService
{
    IssuedToken Create(User user, string? role);
}

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest request);
    Task<MeDto> GetMeAsync();

    /// <summary>Creates a Student account from the public sign-up form and signs it in.</summary>
    Task<LoginResponse> RegisterAsync(RegisterRequest request);

    /// <summary>Emails a password-reset link when an active account has this email. Says nothing about whether one does.</summary>
    Task ForgotPasswordAsync(ForgotPasswordRequest request);

    /// <summary>
    /// The same email, sent by an administrator to an account's owner. Returns the link only when the server sends no email
    /// and the account never had a password, because somebody must then hand the first one over.
    /// </summary>
    Task<string?> SendPasswordLinkAsync(long userId);

    /// <summary>Sets a new password from the emailed link.</summary>
    Task CompletePasswordResetAsync(CompletePasswordResetRequest request);
}

public sealed partial class AuthService(
    UserManager<User> users, IUnitOfWork uow, ITokenService tokens, IPermissionService permissions, ICurrentUserService me,
    IClock clock, IEmailService emails, PasswordLinks links, IAccountRequestService requests) : IAuthService
{
    private const string Invalid = "Invalid email or password.";
    private const int MaxNameLength = 150;
    private const int MaxEmailLength = 256;

    public async Task<LoginResponse> RegisterAsync(RegisterRequest r)
    {
        var fullName = r.FullName?.Trim();
        if (string.IsNullOrEmpty(fullName)) throw new BadRequestException("Enter your full name.");
        if (fullName.Length > MaxNameLength) throw new BadRequestException($"Full name can be at most {MaxNameLength} characters.");

        var email = r.Email?.Trim();
        if (string.IsNullOrEmpty(email)) throw new BadRequestException("Enter your email address.");
        if (email.Length > MaxEmailLength || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || !email.Contains('.'))
            throw new BadRequestException("Enter a valid email address.");

        var phone = NormalizePhone(r.Phone) ?? throw new BadRequestException("Enter a valid Bangladeshi mobile number, e.g. 01712345678.");

        if (string.IsNullOrEmpty(r.Password)) throw new BadRequestException("Choose a password.");
        if (r.Password != r.ConfirmPassword) throw new BadRequestException("The two passwords do not match.");
        if (!r.Declaration) throw new BadRequestException("Confirm that the information you gave is correct.");

        // Only the roles open to the public; staff accounts are made by an administrator.
        var role = string.IsNullOrWhiteSpace(r.AccountType)
            ? Roles.Student
            : Roles.SelfSignUp.FirstOrDefault(x => string.Equals(x, r.AccountType.Trim(), StringComparison.OrdinalIgnoreCase))
              ?? throw new BadRequestException("Choose whether you are joining as a student or as a university teacher.");

        if (await users.FindByEmailAsync(email) is not null)
            throw new ConflictException("An account with this email already exists. Sign in instead.");
        if (await uow.Users.PhoneExistsAsync(phone))
            throw new ConflictException("An account with this mobile number already exists.");

        var user = new User
        {
            FullName = fullName,
            UserName = email,
            Email = email,
            PhoneNumber = phone,
            IsActive = true,
            CreatedAt = clock.UtcNow,
        };
        // Identity checks the password rules here, before anything is stored.
        var created = await users.CreateAsync(user, r.Password);
        if (!created.Succeeded) throw new BadRequestException(string.Join(" ", created.Errors.Select(e => e.Description)));
        var added = await users.AddToRoleAsync(user, role);
        if (!added.Succeeded) throw new BadRequestException(string.Join(" ", added.Errors.Select(e => e.Description)));

        // Empty until the person adds details; each programme's eligibility check reports what is missing.
        if (role == Roles.Trainer) await uow.TrainerProfiles.AddAsync(new TrainerProfile { UserId = user.Id });
        else await uow.StudentProfiles.AddAsync(new StudentProfile { UserId = user.Id });
        await uow.SaveChangesAsync();

        var token = tokens.Create(user, role);
        return new LoginResponse(token.Token, token.ExpiresAt, await BuildMeAsync(user.Id));
    }

    /// <summary>"01712345678" from "01712-345678", "+8801712345678" or "8801712345678"; null if it is not a BD mobile number.</summary>
    internal static string? NormalizePhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("880")) digits = digits[2..];
        return BdMobile().IsMatch(digits) ? digits : null;
    }

    [GeneratedRegex(@"^01[3-9]\d{8}$")]
    private static partial Regex BdMobile();

    public async Task ForgotPasswordAsync(ForgotPasswordRequest r)
    {
        var email = r.Email?.Trim();
        if (string.IsNullOrEmpty(email)) throw new BadRequestException("Enter your email address.");
        var user = await users.FindByEmailAsync(email);
        // Same answer whether or not the account exists, so the form cannot be used to find out who is registered.
        if (user is null || !user.IsActive || string.IsNullOrEmpty(user.Email)) return;
        await QueuePasswordLinkAsync(user);
    }

    public async Task<string?> SendPasswordLinkAsync(long userId)
    {
        var user = await users.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture)) ?? throw new NotFoundException("User", userId);
        if (user.AwaitingApproval) throw new ConflictException("This account is waiting for approval. Its owner gets a link once it is approved.");
        if (!user.IsActive) throw new ConflictException("This account is deactivated. Activate it first.");
        if (emails.CanSend)
        {
            await QueuePasswordLinkAsync(user);
            return null;
        }

        // A reset link on screen would let one administrator into an account that is in use.
        if (user.PasswordHash is not null)
            throw new ConflictException("This server sends no email, so the link cannot reach the owner. Turn on Email in the API's settings.");
        if (!await requests.MaySeeFirstLinkAsync(user))
            throw new ConflictException("This server sends no email, and you asked for this account yourself. Another administrator must get its link.");
        var link = await links.CreateAsync(user);
        await uow.SaveChangesAsync();
        return link.Url;
    }

    private async Task QueuePasswordLinkAsync(User user)
    {
        var link = await links.CreateAsync(user);
        var body = emails.Render(user.FullName, "Reset your Nexus password",
            $"We received a request to reset your password. The link below works for {link.WorksFor} and only once.\nIf you did not ask for this, ignore this email; your password stays the same.",
            link.Url, "Set a new password");
        await emails.QueueAsync(user.Email!, user.FullName, user.Id, "Reset your Nexus password", body, sensitive: true);
        await uow.SaveChangesAsync();
    }

    public async Task CompletePasswordResetAsync(CompletePasswordResetRequest r)
    {
        const string BadLink = "This reset link is invalid or has expired. Ask for a new one.";
        if (string.IsNullOrWhiteSpace(r.Email) || string.IsNullOrWhiteSpace(r.Token)) throw new BadRequestException(BadLink);
        if (string.IsNullOrEmpty(r.NewPassword)) throw new BadRequestException("Choose a new password.");
        if (r.NewPassword != r.ConfirmPassword) throw new BadRequestException("The two passwords do not match.");

        var user = await users.FindByEmailAsync(r.Email.Trim());
        if (user is null || !user.IsActive) throw new BadRequestException(BadLink);
        var result = await links.UseAsync(user, r.Token, r.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))) throw new BadRequestException(BadLink);
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
        // A successful reset also lifts a lockout from earlier failed sign-ins.
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await uow.SaveChangesAsync();
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Email) || string.IsNullOrEmpty(r.Password)) throw new BadRequestException("Enter your email and password.");
        var user = await users.FindByEmailAsync(r.Email.Trim()) ?? throw new UnauthorizedException(Invalid);
        if (await users.IsLockedOutAsync(user)) throw new UnauthorizedException("Too many failed attempts. Try again in a few minutes.");

        if (!await users.CheckPasswordAsync(user, r.Password))
        {
            await users.AccessFailedAsync(user);
            throw new UnauthorizedException(Invalid);
        }
        if (!user.IsActive) throw new UnauthorizedException("This account is deactivated. Contact the administrator.");
        await users.ResetAccessFailedCountAsync(user);

        var role = await uow.Users.GetRoleNameAsync(user.Id);
        var token = tokens.Create(user, role);
        return new LoginResponse(token.Token, token.ExpiresAt, await BuildMeAsync(user.Id));
    }

    public async Task<MeDto> GetMeAsync() => await BuildMeAsync(me.RequireUserId());

    private async Task<MeDto> BuildMeAsync(long userId)
    {
        var found = await uow.Users.GetAsync(userId) ?? throw new UnauthorizedException("Your session has ended. Sign in again.");
        if (!found.User.IsActive) throw new UnauthorizedException("This account is deactivated. Contact the administrator.");
        var perms = await permissions.GetForUserAsync(userId);
        var u = found.User;
        // Attendance is for interns with a running internship; their employee id is their user id.
        var statuses = await uow.Applications.GetStatusesForStudentAsync(userId);
        long? employeeId = statuses.Contains(ApplicationStatus.Active) ? userId : null;
        return new MeDto(u.Id, u.FullName, u.Email!, found.Role, u.Designation, u.Department?.Name, perms.OrderBy(p => p).ToList(), employeeId, u.Duty?.ToString());
    }
}
