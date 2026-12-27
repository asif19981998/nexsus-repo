using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Users;

/// <summary>
/// Payout accounts (where a person is paid) and the payment details paid rows keep. The person sets the account on
/// their profile; whoever pays sees it in full, pays outside the system, then records the reference and the receipt.
/// </summary>
public interface IPayoutService
{
    Task<MyPayoutDto> GetMineAsync();
    Task<MyPayoutDto> SaveMineAsync(PayoutAccountRequest request);

    /// <summary>A payee's account in full, for someone who may pay allowances, stipends or honoraria.</summary>
    Task<PayoutAccountDto> GetForPayeeAsync(long userId);

    /// <summary>Masked accounts by user id, for lists. Users with no account are left out.</summary>
    Task<Dictionary<long, string>> MaskedForAsync(IEnumerable<long> userIds);

    /// <summary>
    /// Checks the reference, loads the payee's account and saves the receipt. Call it after every other check of the
    /// payment, and <see cref="Discard"/> the receipt if saving the payment then fails.
    /// </summary>
    Task<(PayoutAccount Account, string TransactionRef, StoredProof? Proof)> PrepareAsync(long payeeId, string payeeName, PaymentRequest request);

    /// <summary>The same for a payee who is not a person: checks the reference and saves the receipt.</summary>
    Task<(string TransactionRef, StoredProof? Proof)> PrepareReceiptAsync(PaymentRequest request);

    void Discard(StoredProof? proof);

    /// <summary>The receipt of a paid row. The caller has checked that the user may see the row.</summary>
    DocumentFile OpenProof(IPaymentRecord row);

    Task<DocumentFile> OpenBillProofAsync(long applicationId, string month);
    Task<DocumentFile> OpenStipendProofAsync(long traineeId, int no);
    Task<DocumentFile> OpenHonorariumProofAsync(string kind, long sourceId);
}

public sealed class PayoutService(
    IUnitOfWork uow, IRepository<PayoutAccount> accounts, IRepository<SoftSkillHonorarium> honoraria,
    ICurrentUserService me, IPermissionService permissions, IDocumentStorage storage, 
    INotificationService notify, IInstitutionScope scope) : IPayoutService
{
    private static readonly string[] PayPermissions =
    [
        Permissions.BillPay, Permissions.SoftSkill.StipendPay, Permissions.SoftSkill.HonorariumPay,
        Permissions.BillApprove, Permissions.SoftSkill.StipendApprove, Permissions.SoftSkill.HonorariumApprove,
    ];

    public async Task<MyPayoutDto> GetMineAsync()
    {
        var account = await accounts.GetSingleAsync(a => a.UserId == me.RequireUserId());
        return new MyPayoutDto(account is null ? null : ToDto(account));
    }

    public async Task<MyPayoutDto> SaveMineAsync(PayoutAccountRequest r)
    {
        var userId = me.RequireUserId();
        if (!Enum.TryParse<PayoutMethod>(r.Method, true, out var method) || !Enum.IsDefined(method))
            throw new BadRequestException("Choose bKash, Nagad, Rocket or a bank account.");

        var name = r.AccountName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length < 3) throw new BadRequestException("Enter the name the account is registered in.");
        if (name.Length > PayoutAccount.MaxNameLength) throw new BadRequestException($"The account name can be at most {PayoutAccount.MaxNameLength} characters.");

        var number = PayoutRules.Digits(r.AccountNumber);
        string? bank = null, branch = null, routing = null;
        if (PayoutRules.IsWallet(method))
        {
            if (number.StartsWith("+880")) number = number[3..];
            else if (number.StartsWith("880")) number = number[2..];
            if (!PayoutRules.WalletNumber().IsMatch(number))
                throw new BadRequestException($"Enter the {PayoutRules.Label(method)} number as 11 digits, e.g. 01712345678.");
        }
        else
        {
            if (!PayoutRules.BankAccountNumber().IsMatch(number)) throw new BadRequestException("Enter the bank account number: 6 to 20 digits.");
            bank = r.BankName?.Trim();
            branch = r.BranchName?.Trim();
            routing = PayoutRules.Digits(r.RoutingNumber);
            if (string.IsNullOrEmpty(bank) || bank.Length > PayoutAccount.MaxNameLength) throw new BadRequestException("Enter the bank's name.");
            if (string.IsNullOrEmpty(branch) || branch.Length > PayoutAccount.MaxNameLength) throw new BadRequestException("Enter the branch.");
            if (!PayoutRules.RoutingNumber().IsMatch(routing)) throw new BadRequestException("Enter the branch's routing number: 9 digits.");
        }

        var existing = await accounts.GetSingleAsync(a => a.UserId == userId);
        var account = existing is null
            ? new PayoutAccount { UserId = userId, AccountName = name, AccountNumber = number }
            : (await accounts.GetByIdAsync(existing.Id))!;
        var before = existing is null ? null : PayoutRules.Full(existing);

        account.Method = method;
        account.AccountName = name;
        account.AccountNumber = number;
        account.BankName = bank;
        account.BranchName = branch;
        account.RoutingNumber = routing;
        if (before == PayoutRules.Full(account)) return new MyPayoutDto(ToDto(account));

        if (existing is null) await accounts.AddAsync(account);
        var masked = PayoutRules.Masked(account);
        // Told by email too: a changed account is how a stolen login would steal the payments.
        await notify.NotifyAsync(userId, "Payment account changed",
            $"Your payments now go to {masked}. If you did not make this change, contact the Commission at once.", Links.MyProfile, email: existing is not null);
        await uow.SaveChangesAsync();
        return new MyPayoutDto(ToDto(account));
    }

    public async Task<PayoutAccountDto> GetForPayeeAsync(long userId)
    {
        await RequireAnyAsync(PayPermissions);
        // An institution sees only the accounts of people its own batches pay.
        if (await scope.IdAsync() is { } institutionId && !await uow.Users.IsPayeeOfInstitutionAsync(userId, institutionId))
            throw new NotFoundException("User", userId);
        var account = await accounts.GetSingleAsync(a => a.UserId == userId)
            ?? throw new NotFoundException("This person has not set a payment account yet.");
        return ToDto(account);
    }

    public async Task<Dictionary<long, string>> MaskedForAsync(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        return (await accounts.FindAsync(a => ids.Contains(a.UserId))).ToDictionary(a => a.UserId, PayoutRules.Masked);
    }

    public async Task<(PayoutAccount Account, string TransactionRef, StoredProof? Proof)> PrepareAsync(long payeeId, string payeeName, PaymentRequest r)
    {
        CheckReference(r);
        var account = await accounts.GetSingleAsync(a => a.UserId == payeeId)
            ?? throw new ConflictException($"{payeeName} has not set a payment account (bKash, Nagad, Rocket or bank) on their profile yet.");
        var (reference, proof) = await PrepareReceiptAsync(r);
        return (account, reference, proof);
    }

    private static string CheckReference(PaymentRequest r)
    {
        var reference = r.TransactionRef?.Trim() ?? "";
        return PayoutRules.TransactionRef().IsMatch(reference) ? reference
            : throw new BadRequestException("Enter the bKash TrxID or the bank's reference: 4 to 50 letters or digits.");
    }

    public async Task<(string TransactionRef, StoredProof? Proof)> PrepareReceiptAsync(PaymentRequest r)
    {
        var reference = CheckReference(r);
        if (r.Proof is not { } f) return (reference, null);
        if (f.Length <= 0) throw new BadRequestException("The receipt file is empty.");
        if (f.Length > PayoutRules.MaxProofBytes) throw new BadRequestException("The receipt can be at most 5 MB.");
        var extension = Path.GetExtension(f.FileName ?? "").ToLowerInvariant();
        if (!PayoutRules.ProofExtensions.Contains(extension)) throw new BadRequestException("Attach the receipt as PDF, JPG or PNG.");
        var head = new byte[DocumentRules.SniffBytes];
        int read;
        await using (var s = f.Open()) read = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        var contentType = DocumentRules.Sniff(extension, head.AsSpan(0, read))
            ?? throw new BadRequestException("The receipt is not a real PDF, JPG or PNG.");

        string stored;
        await using (var content = f.Open()) stored = await storage.SaveAsync(content, extension);
        return (reference, new StoredProof(stored, DocumentRules.CleanFileName(f.FileName), contentType));
    }

    public void Discard(StoredProof? proof)
    {
        if (proof is not null) storage.Delete(proof.StoredName);
    }

    public async Task<DocumentFile> OpenBillProofAsync(long applicationId, string month)
    {
        var app = await uow.Applications.GetDetailAsync(applicationId);
        var bill = app?.Internship?.Bills.FirstOrDefault(b => b.Month == month);
        if (app is null || bill is null || !await MayReadAsync(app.StudentId, app.Batch.InstitutionId, Permissions.BillView, Permissions.BillPay))
            throw new NotFoundException("Receipt", $"{applicationId} {month}");
        return Open(bill);
    }

    public async Task<DocumentFile> OpenStipendProofAsync(long traineeId, int no)
    {
        var t = await uow.SoftSkillTrainees.GetDetailAsync(traineeId);
        var row = t?.Stipends.FirstOrDefault(s => s.AssessmentNo == no);
        if (t is null || row is null || !await MayReadAsync(t.Application.StudentId, t.UniversityGroup.Batch.InstitutionId, Permissions.SoftSkill.StipendView, Permissions.SoftSkill.StipendPay))
            throw new NotFoundException("Receipt", $"{traineeId} {no}");
        return Open(row);
    }

    public async Task<DocumentFile> OpenHonorariumProofAsync(string kind, long sourceId)
    {
        if (!Enum.TryParse<HonorariumKind>(kind, true, out var k) || !Enum.IsDefined(k)) throw new NotFoundException("Receipt", $"{kind} {sourceId}");
        var row = await honoraria.GetSingleAsync(h => h.Kind == k && h.SourceId == sourceId);
        var group = row is null ? null : await uow.SoftSkillUniversityGroups.GetByIdAsync(row.UniversityGroupId);
        var batch = group is null ? null : await uow.SoftSkillBatches.GetByIdAsync(group.BatchId);
        if (row is null || !await MayReadAsync(row.PersonId, batch?.InstitutionId, Permissions.SoftSkill.HonorariumView, Permissions.SoftSkill.HonorariumPay))
            throw new NotFoundException("Receipt", $"{kind} {sourceId}");
        return Open(row);
    }

    // ---------- helpers ----------

    /// <summary>
    /// The payee, or staff who may see that kind of payment in batches of <paramref name="institutionId"/> (null: the
    /// Commission's). Others are told it does not exist.
    /// </summary>
    private async Task<bool> MayReadAsync(long payeeId, long? institutionId, params string[] staffPermissions)
    {
        if (me.RequireUserId() == payeeId) return true;
        foreach (var p in staffPermissions)
            if (await permissions.HasAsync(p)) return await scope.CoversAsync(institutionId);
        return false;
    }

    private async Task RequireAnyAsync(string[] any)
    {
        foreach (var p in any)
            if (await permissions.HasAsync(p)) return;
        throw new ForbiddenException("You cannot pay allowances, stipends or honoraria.");
    }

    public DocumentFile OpenProof(IPaymentRecord row) => Open(row);

    private DocumentFile Open(IPaymentRecord row)
    {
        if (row.ProofStoredName is null) throw new NotFoundException("No receipt was attached to this payment.");
        var content = storage.OpenRead(row.ProofStoredName) ?? throw new NotFoundException("The receipt file is missing.");
        return new DocumentFile(content, row.ProofContentType ?? "application/octet-stream", row.ProofFileName ?? "receipt");
    }

    private static PayoutAccountDto ToDto(PayoutAccount a) =>
        new(a.Method.ToString(), PayoutRules.Label(a.Method), a.AccountName, a.AccountNumber, a.BankName, a.BranchName, a.RoutingNumber,
            PayoutRules.Masked(a), a.LastModifiedAt ?? a.CreatedAt);
}
