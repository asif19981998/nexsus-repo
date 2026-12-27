using System.Text.RegularExpressions;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Enums;

namespace Nexus.Application.Rules;

/// <summary>
/// How a paid row shows its payment: the account (number hidden), the bKash TrxID or bank reference, and where to fetch
/// the receipt. Null on rows not paid yet, and on rows paid before payment details were recorded.
/// </summary>
public sealed record PaymentInfo(string? Via, string? PaidTo, string? TransactionRef, string? ProofUrl);

/// <summary>Who approved a payment and when. ById lets the screen tell an approver that someone else must pay.</summary>
public sealed record ApprovalInfo(long? ById, string? By, DateTime At);

/// <summary>Checks and display for payout accounts, and the payment details a paid row keeps.</summary>
public static partial class PayoutRules
{
    /// <summary>A receipt is a screenshot or a bank PDF; it need not be large.</summary>
    public const long MaxProofBytes = 5 * 1024 * 1024;

    public static readonly string[] ProofExtensions = [".pdf", ".jpg", ".jpeg", ".png"];

    public static string Label(PayoutMethod m) => m switch
    {
        PayoutMethod.Bkash => "bKash",
        PayoutMethod.Nagad => "Nagad",
        PayoutMethod.Rocket => "Rocket",
        _ => "Bank",
    };

    public static bool IsWallet(PayoutMethod m) => m != PayoutMethod.Bank;

    /// <summary>A Bangladeshi mobile number as wallets use it: 01 then 3–9, 11 digits.</summary>
    [GeneratedRegex(@"^01[3-9]\d{8}$")]
    public static partial Regex WalletNumber();

    [GeneratedRegex(@"^\d{6,20}$")]
    public static partial Regex BankAccountNumber();

    [GeneratedRegex(@"^\d{9}$")]
    public static partial Regex RoutingNumber();

    /// <summary>Letters, digits and the separators banks put in references.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-/_.]{3,49}$")]
    public static partial Regex TransactionRef();

    /// <summary>Spaces and dashes people type into numbers.</summary>
    public static string Digits(string? s) => new((s ?? "").Where(c => c is not (' ' or '-')).ToArray());

    /// <summary>"bKash 017•••••245" or "Sonali Bank ••••7890".</summary>
    public static string Masked(PayoutAccount a)
    {
        var n = a.AccountNumber;
        return IsWallet(a.Method)
            ? $"{Label(a.Method)} {n[..3]}•••••{n[^3..]}"
            : $"{a.BankName} ••••{(n.Length > 4 ? n[^4..] : n)}";
    }

    /// <summary>Everything the payer needs, on one line: what a paid row keeps as <see cref="IPaymentRecord.PaidTo"/>.</summary>
    public static string Full(PayoutAccount a) => IsWallet(a.Method)
        ? $"{Label(a.Method)} {a.AccountNumber} · {a.AccountName}"
        : $"{a.BankName}, {a.BranchName} branch · A/C {a.AccountNumber} · Routing {a.RoutingNumber} · {a.AccountName}";

    /// <summary>Copies the account onto the paid row, with the reference and the receipt.</summary>
    public static void Apply(IPaymentRecord row, PayoutAccount a, string transactionRef, StoredProof? proof)
    {
        row.PaidVia = Label(a.Method);
        row.PaidTo = Full(a);
        row.PaidToMasked = Masked(a);
        row.TransactionRef = transactionRef;
        row.ProofStoredName = proof?.StoredName;
        row.ProofFileName = proof?.FileName;
        row.ProofContentType = proof?.ContentType;
    }

    // ---------- two steps: approve, then pay ----------

    /// <summary>Approved for exactly this amount. A changed amount needs a new approval.</summary>
    public static bool IsApproved(IPaymentRecord? row, int amount) => row?.ApprovedAt is not null && row.ApprovedAmount == amount;

    public static void Approve(IPaymentRecord row, int amount, long byId, string? byName, DateTime at)
    {
        row.ApprovedAt = at;
        row.ApprovedById = byId;
        row.ApprovedByName = byName;
        row.ApprovedAmount = amount;
    }

    public static void ClearApproval(IPaymentRecord row)
    {
        row.ApprovedAt = null;
        row.ApprovedById = null;
        row.ApprovedByName = null;
        row.ApprovedAmount = null;
    }

    /// <summary>The Commission's payments take two accounts. An institution has only one, which does both steps.</summary>
    /// <param name="payerInstitutionId">The institution the payer is limited to; null for the Commission.</param>
    public static void RequireOtherPayer(IPaymentRecord row, long payerId, long? payerInstitutionId)
    {
        if (payerInstitutionId is null && row.ApprovedById == payerId) throw new ForbiddenException("You approved this payment, so another account must pay it.");
    }

    /// <summary>Why a payment is sent back to its approver.</summary>
    public static string SendBackReason(string? reason)
    {
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text)) throw new BadRequestException("Say why the payment is sent back.");
        return text.Length <= MaxSendBackReason ? text : throw new BadRequestException($"The reason can have at most {MaxSendBackReason} characters.");
    }

    public const int MaxSendBackReason = 500;

    public static ApprovalInfo? Approval(IPaymentRecord? row) =>
        row?.ApprovedAt is { } at ? new ApprovalInfo(row.ApprovedById, row.ApprovedByName, at) : null;

    public static PaymentInfo? Info(IPaymentRecord? row, string proofUrl) =>
        row is null || (row.PaidVia is null && row.TransactionRef is null) ? null
            : new PaymentInfo(row.PaidVia, row.PaidToMasked, row.TransactionRef, row.ProofStoredName is null ? null : proofUrl);

    // Where the API serves each kind of receipt (relative to /api/v1).
    public static string BillProofUrl(long applicationId, string month) => $"/payments/bill/{applicationId}/{month}/proof";
    public static string StipendProofUrl(long traineeId, int no) => $"/payments/stipend/{traineeId}/{no}/proof";
    public static string HonorariumProofUrl(string kind, long sourceId) => $"/payments/honorarium/{kind}/{sourceId}/proof";
}

/// <summary>A receipt already saved to private storage.</summary>
public sealed record StoredProof(string StoredName, string FileName, string ContentType);
