using Microsoft.AspNetCore.Identity;
using Nexus.Application.Services.Common;
using Nexus.Domain.Entities.Identity;

namespace Nexus.Application.Services.Users;

/// <summary>A link to the page that sets a password, and how long it works ("7 days").</summary>
public sealed record PasswordLink(string Url, string WorksFor);

/// <summary>
/// Links to choose an account's password. They go to the account's own email address, so only its owner sets it. The
/// first password's link lives for days, because the owner may not be waiting for it. Every link works once.
/// </summary>
public sealed class PasswordLinks(UserManager<User> users, IEmailService emails)
{
    /// <summary>Identity's name for the token provider behind the first password's link.</summary>
    public const string FirstPasswordProvider = "FirstPassword";

    private const string FirstPasswordPurpose = "FirstPassword";

    public static readonly TimeSpan FirstPasswordLifespan = TimeSpan.FromDays(7);
    public static readonly TimeSpan ResetLifespan = TimeSpan.FromMinutes(30);

    public async Task<PasswordLink> CreateAsync(User user)
    {
        var first = user.PasswordHash is null;
        var token = first
            ? await users.GenerateUserTokenAsync(user, FirstPasswordProvider, FirstPasswordPurpose)
            : await users.GeneratePasswordResetTokenAsync(user);
        return new PasswordLink(
            emails.AppUrl($"/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}"),
            first ? $"{FirstPasswordLifespan.TotalDays} days" : $"{ResetLifespan.TotalMinutes} minutes");
    }

    /// <summary>Sets the password when the token fits. An "InvalidToken" error means the link is wrong, old or used.</summary>
    public async Task<IdentityResult> UseAsync(User user, string token, string newPassword)
    {
        if (user.PasswordHash is not null) return await users.ResetPasswordAsync(user, token, newPassword);
        return await users.VerifyUserTokenAsync(user, FirstPasswordProvider, FirstPasswordPurpose, token)
            ? await users.AddPasswordAsync(user, newPassword)
            : IdentityResult.Failed(users.ErrorDescriber.InvalidToken());
    }
}
