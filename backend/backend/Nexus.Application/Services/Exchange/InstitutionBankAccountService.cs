using Nexus.Application.Data;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Exchange;

/// <summary>The bank account an institution is paid into: the institution sets it, the Commission reads it when paying.</summary>
public interface IInstitutionBankAccountService
{
    /// <summary>The caller's own institution's. Account is null until one is set.</summary>
    Task<MyPayoutDto> GetMineAsync();
    Task<MyPayoutDto> SaveMineAsync(PayoutAccountRequest request);

    /// <summary>An institution's account in the form payments copy; null until one is set.</summary>
    Task<PayoutAccount?> FindAsync(long institutionId);
    PayoutAccountDto ToDto(PayoutAccount account);
}

public sealed class InstitutionBankAccountService(
    IUnitOfWork uow, IRepository<InstitutionBankAccount> accounts, IInstitutionScope scope,
    INotificationService notify) : IInstitutionBankAccountService
{
    public async Task<MyPayoutDto> GetMineAsync() =>
        new(await FindAsync((await MineAsync()).Id) is { } a ? ToDto(a) : null);

    public async Task<MyPayoutDto> SaveMineAsync(PayoutAccountRequest r)
    {
        var institution = await MineAsync();
        var name = Text(r.AccountName, "the account name");
        var number = PayoutRules.Digits(r.AccountNumber);
        var bank = Text(r.BankName, "the bank's name");
        var branch = Text(r.BranchName, "the branch");
        var routing = PayoutRules.Digits(r.RoutingNumber);
        if (!PayoutRules.BankAccountNumber().IsMatch(number)) throw new BadRequestException("Enter the bank account number: 6 to 20 digits.");
        if (!PayoutRules.RoutingNumber().IsMatch(routing)) throw new BadRequestException("Enter the branch's routing number: 9 digits.");

        var before = await FindAsync(institution.Id);
        var existing = await accounts.GetSingleAsync(a => a.InstitutionId == institution.Id);
        var account = existing is null
            ? new InstitutionBankAccount { InstitutionId = institution.Id, AccountName = name, AccountNumber = number, BankName = bank, BranchName = branch, RoutingNumber = routing }
            : (await accounts.GetByIdAsync(existing.Id))!;
        account.AccountName = name;
        account.AccountNumber = number;
        account.BankName = bank;
        account.BranchName = branch;
        account.RoutingNumber = routing;
        var now = Payable(account);
        if (before is not null && PayoutRules.Full(before) == PayoutRules.Full(now)) return new MyPayoutDto(ToDto(before));

        if (existing is null) await accounts.AddAsync(account);
        var masked = PayoutRules.Masked(now);
        if (before is not null)
        {
            // Whoever pays next should know: a changed account is how a stolen login would steal the money.
            await notify.NotifyHoldersAsync(Permissions.Exchange.ProposalDecide, null, "An institution changed its bank account",
                $"{institution.Name} is now paid to {masked}. Confirm it with the institution before the next payment.", Links.Exchange);
            await notify.NotifyHoldersAsync(Permissions.Exchange.BankAccountManage, institution.Id, "Bank account changed",
                $"UGC now pays your institution to {masked}. If nobody at your office did this, contact the Commission at once.", Links.Exchange);
        }
        await uow.SaveChangesAsync();
        return new MyPayoutDto(ToDto((await FindAsync(institution.Id))!));
    }

    public async Task<PayoutAccount?> FindAsync(long institutionId) =>
        await accounts.GetSingleAsync(a => a.InstitutionId == institutionId) is { } a ? Payable(a) : null;

    public PayoutAccountDto ToDto(PayoutAccount a) =>
        new(a.Method.ToString(), PayoutRules.Label(a.Method), a.AccountName, a.AccountNumber, a.BankName, a.BranchName, a.RoutingNumber,
            PayoutRules.Masked(a), a.LastModifiedAt ?? a.CreatedAt);

    private async Task<University> MineAsync() =>
        await scope.GetAsync() ?? throw new ForbiddenException("Only an institution has a bank account here.");

    private static PayoutAccount Payable(InstitutionBankAccount a) => new()
    {
        Method = PayoutMethod.Bank,
        AccountName = a.AccountName,
        AccountNumber = a.AccountNumber,
        BankName = a.BankName,
        BranchName = a.BranchName,
        RoutingNumber = a.RoutingNumber,
        CreatedAt = a.CreatedAt,
        LastModifiedAt = a.LastModifiedAt,
    };

    private static string Text(string? value, string what)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) throw new BadRequestException($"Enter {what}.");
        return text.Length <= InstitutionBankAccount.MaxTextLength ? text
            : throw new BadRequestException($"Enter {what} in at most {InstitutionBankAccount.MaxTextLength} characters.");
    }
}
