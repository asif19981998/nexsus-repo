using Nexus.Domain.Abstractions;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities.Identity;

/// <summary>
/// The account a person is paid into: a mobile wallet (bKash, Nagad, Rocket) or a bank account. One per person, set by
/// the person on their profile. Payments copy it at the moment of paying (<see cref="IPaymentRecord"/>), so a later
/// change never rewrites where an earlier payment went.
/// </summary>
public class PayoutAccount : Entity<long>
{
    public const int MaxNameLength = 100;
    public const int MaxNumberLength = 30;

    public long UserId { get; set; }
    public User User { get; set; } = default!;

    public PayoutMethod Method { get; set; }

    /// <summary>The name the wallet or bank account is registered in.</summary>
    public required string AccountName { get; set; }

    /// <summary>The wallet's mobile number (01XXXXXXXXX), or the bank account number.</summary>
    public required string AccountNumber { get; set; }

    /// <summary>Bank accounts only.</summary>
    public string? BankName { get; set; }
    public string? BranchName { get; set; }

    /// <summary>Bank accounts only: the 9-digit routing number of the branch.</summary>
    public string? RoutingNumber { get; set; }
}

/// <summary>
/// What a paid row records about the payment itself: the account it went to (copied when paid), the transaction
/// reference from bKash or the bank, and the receipt, if one was attached. Kept on allowance bills, soft-skill
/// stipends and honoraria alike.
/// </summary>
public interface IPaymentRecord
{
    public const int MaxPaidToLength = 300;
    public const int MaxTransactionRefLength = 50;

    /// <summary>
    /// A payment takes two accounts: one approves the amount, another pays it. Null while it waits for approval, and on
    /// rows paid before approval existed.
    /// </summary>
    DateTime? ApprovedAt { get; set; }
    long? ApprovedById { get; set; }
    string? ApprovedByName { get; set; }

    /// <summary>The approval holds for this amount only; when the amount due changes, it is approved again.</summary>
    int? ApprovedAmount { get; set; }

    /// <summary>"bKash", "Nagad", "Rocket" or "Bank".</summary>
    string? PaidVia { get; set; }

    /// <summary>The whole account, as it was when paid: name, number, and for a bank the bank, branch and routing number.</summary>
    string? PaidTo { get; set; }

    /// <summary>The same with the number hidden but for its last digits, for lists and slips.</summary>
    string? PaidToMasked { get; set; }

    /// <summary>The bKash TrxID or the bank's reference.</summary>
    string? TransactionRef { get; set; }

    /// <summary>The receipt in private document storage, if one was attached.</summary>
    string? ProofStoredName { get; set; }
    string? ProofFileName { get; set; }
    string? ProofContentType { get; set; }
}
