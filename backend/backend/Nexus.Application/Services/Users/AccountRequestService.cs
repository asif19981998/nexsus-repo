using System.Net;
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

public interface IAccountRequestService
{
    /// <summary>Every account waiting for approval.</summary>
    Task<List<AccountRequestDto>> ListAsync();

    /// <summary>
    /// Refuses an account nobody could approve, before anything is saved. Also a second administrator who is not a head of
    /// office: that account needs no approval, but the ones after it need a head who can give it.
    /// </summary>
    Task RequireApproverAsync(string role, Duty? duty);

    /// <summary>
    /// Asks for the approval of an account that was just saved without a password. A second administrator starts at once
    /// instead, because nobody exists yet to approve them; only then can this return a link, as <see cref="ApproveAsync"/> does.
    /// </summary>
    Task<string?> SubmitAsync(User user, string role);

    Task<ApprovedAccountDto> ApproveAsync(long userId);

    /// <summary>Removes the account. The person who asked for it may do so too, without giving a reason.</summary>
    Task RejectAsync(long userId, string? reason);

    /// <summary>
    /// Whether the caller may see the link that sets an account's first password, on a server that sends no email. Never the
    /// person who asked for the account, except for the one that needed no approval.
    /// </summary>
    Task<bool> MaySeeFirstLinkAsync(User user);
}

/// <summary>
/// The second approval of new Admin and Institution accounts (<see cref="Roles.NeedApproval"/>). Without it one person could
/// open a second account and both approve and pay a payment. The Commission's heads decide on all of them.
/// </summary>
public sealed class AccountRequestService(
    UserManager<User> userManager, IUnitOfWork uow, ICurrentUserService me, IClock clock, INotificationService notify, IEmailService emails, PasswordLinks links) : IAccountRequestService
{
    private const int MaxReasonLength = 300;

    public async Task<List<AccountRequestDto>> ListAsync()
    {
        var rows = await uow.Users.ListAwaitingApprovalAsync();
        var names = await uow.Users.GetNamesAsync(rows.Select(r => r.User.CreatedById).OfType<long>().ToList());
        return rows.Select(r => new AccountRequestDto(
            r.User.Id, r.User.FullName, r.User.Email!, r.User.PhoneNumber, r.Role, r.User.Designation, r.User.Institution?.Name,
            r.User.Duty?.ToString(), r.User.CreatedById, names.GetValueOrDefault(r.User.CreatedById ?? 0), r.User.CreatedAt)).ToList();
    }

    public async Task RequireApproverAsync(string role, Duty? duty)
    {
        if (await StartsAtOnceAsync(role))
        {
            if (duty != Duty.Head)
                throw new BadRequestException("You are the only administrator, so the next one must be a head of office too: every account after that needs another head's approval.");
        }
        else if ((await ApproversAsync()).Count == 0)
            throw new ConflictException("Another head of office must approve this account, but no other one is active. Make another administrator a head of office, or activate one, on the Users page first.");
    }

    public async Task<string?> SubmitAsync(User user, string role)
    {
        var request = await RequestAsync(user, role);
        if (await StartsAtOnceAsync(role)) return await StartAsync(request);
        foreach (var id in await ApproversAsync())
            await notify.NotifyAsync(id, "New account to approve",
                $"{me.FullName} asked for an account for {user.FullName}: {request}. It cannot be used until you or another person approves it.", Links.AccountRequests);
        return null;
    }

    public async Task<ApprovedAccountDto> ApproveAsync(long userId)
    {
        var request = await WaitingAsync(userId);
        var user = request.User;
        if (user.CreatedById == me.RequireUserId()) throw new ForbiddenException("You asked for this account, so another person must approve it.");
        if (user.InstitutionId is { } institutionId && (await uow.Users.ListInstitutionAccountsAsync(institutionId)).FirstOrDefault(a => a.IsActive) is { } current)
            throw new ConflictException($"This institution already has its account, {current.Email}. Reject this one, or deactivate the other on the Users page first.");
        await TellRequesterAsync(user, "Account approved", $"{me.FullName} approved the account of {user.FullName} ({user.Email}).");
        return new ApprovedAccountDto(user.FullName, user.Email!, await StartAsync(request));
    }

    public async Task RejectAsync(long userId, string? reason)
    {
        var request = await WaitingAsync(userId);
        var user = request.User;
        var own = user.CreatedById == me.RequireUserId();
        var why = reason?.Trim();
        if (!own && string.IsNullOrEmpty(why)) throw new BadRequestException("Say why the account is not approved.");
        if (why?.Length > MaxReasonLength) throw new BadRequestException($"The reason can have at most {MaxReasonLength} characters.");

        if (!own) await TellRequesterAsync(user, "Account not approved", $"{me.FullName} did not approve the account of {user.FullName} ({user.Email}): {why}");
        RequireSaved(await userManager.DeleteAsync(user));
    }

    public async Task<bool> MaySeeFirstLinkAsync(User user) =>
        user.CreatedById != me.RequireUserId() || await StartsAtOnceAsync(await uow.Users.GetRoleNameAsync(user.Id));

    // ---------- helpers ----------

    /// <summary>An account with what the people deciding on it read: "a@b.bd, Institution at University of Dhaka".</summary>
    private sealed record Request(User User, string Role, string? Institution)
    {
        public string Label => (Role == Roles.Admin && User.Duty is { } duty ? $"{Role}, {Duties.Label(duty)}" : Role) + (Institution is null ? "" : $" at {Institution}");

        public override string ToString() => $"{User.Email}, {Label}";
    }

    private async Task<Request> RequestAsync(User user, string? role) =>
        new(user, role ?? "No role", user.InstitutionId is { } id ? (await uow.Universities.GetSingleAsync(u => u.Id == id))?.Name : null);

    private async Task<Request> WaitingAsync(long userId)
    {
        var user = await uow.Users.GetTrackedWithProfileAsync(userId) ?? throw new NotFoundException("This account request is no longer there.");
        if (!user.AwaitingApproval) throw new ConflictException("This account is not waiting for approval.");
        return await RequestAsync(user, await uow.Users.GetRoleNameAsync(userId));
    }

    /// <summary>The Commission's heads, without the caller.</summary>
    private async Task<List<long>> ApproversAsync() =>
        (await uow.Users.ListIdsWithPermissionAsync(Permissions.UsersManage, null)).Where(id => id != me.UserId).ToList();

    /// <summary>
    /// True for an administrator's account while the caller is the only administrator who ever had a password. One who was
    /// deactivated still counts: otherwise deactivating the others would be a way around the approval.
    /// </summary>
    private async Task<bool> StartsAtOnceAsync(string? role) => role == Roles.Admin && !await uow.Users.HasOtherAdminAsync(me.RequireUserId());

    /// <summary>
    /// Switches the account on, saves what was queued with it, and emails its owner a link to choose the password.
    /// Returns the link only when the server sends no email, for the caller to hand over.
    /// </summary>
    private async Task<string?> StartAsync(Request request)
    {
        var user = request.User;
        user.AwaitingApproval = false;
        user.IsActive = true;
        user.LastModifiedAt = clock.UtcNow;
        user.LastModifiedById = me.UserId;

        var link = await links.CreateAsync(user);
        var emailed = emails.CanSend;
        if (emailed)
        {
            static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
            const string subject = "Your Nexus account is ready";
            await emails.QueueAsync(user.Email!, user.FullName, user.Id, subject, emails.Render(user.FullName, subject,
                $"An account was opened for you on Nexus. Choose your password to start. The link below works for {link.WorksFor} and only once; after that, use \"Forgot password\" on the sign-in page.",
                link.Url, "Choose your password", $"""
                <table style="margin:8px 0 16px;border-collapse:collapse">
                  <tr><td style="padding:4px 12px 4px 0;color:#64748b">Role</td><td style="padding:4px 0"><b>{E(request.Label)}</b></td></tr>
                  <tr><td style="padding:4px 12px 4px 0;color:#64748b">Email</td><td style="padding:4px 0"><b>{E(user.Email)}</b></td></tr>
                </table>
                """), sensitive: true);
        }
        RequireSaved(await userManager.UpdateAsync(user));
        // The institution's students' documents still waiting may now go to this account's queue.
        if (user.InstitutionId is { } institutionId) await uow.Documents.RerouteWaitingAsync(institutionId: institutionId);
        return emailed ? null : link.Url;
    }

    /// <summary>Identity saves against the row's version, so of two people deciding at once only the first succeeds.</summary>
    private static void RequireSaved(IdentityResult result)
    {
        if (!result.Succeeded) throw new ConflictException("Another person has just changed this account. Reload the page.");
    }

    private async Task TellRequesterAsync(User user, string title, string body)
    {
        if (user.CreatedById is not { } asker) return;
        await notify.NotifyAsync(asker, title, body, user.InstitutionId is null ? Links.Users : Links.Institutions);
    }
}
