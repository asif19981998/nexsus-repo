using Nexus.Application.Dtos.Documents;

namespace Nexus.Application.Dtos.Users;

/// <summary>A payout account in full: for its owner, and for the finance section when paying.</summary>
public sealed record PayoutAccountDto(
    string Method, string MethodLabel, string AccountName, string AccountNumber,
    string? BankName, string? BranchName, string? RoutingNumber, string Masked, DateTime UpdatedAt);

/// <summary>The signed-in user's payout account; Account is null until one is set.</summary>
public sealed record MyPayoutDto(PayoutAccountDto? Account);

public sealed class PayoutAccountRequest
{
    /// <summary>Bkash, Nagad, Rocket or Bank.</summary>
    public string? Method { get; set; }
    public string? AccountName { get; set; }
    public string? AccountNumber { get; set; }
    public string? BankName { get; set; }
    public string? BranchName { get; set; }
    public string? RoutingNumber { get; set; }
}

/// <summary>What the payer enters when paying: the TrxID or bank reference, and optionally the receipt.</summary>
public sealed record PaymentRequest(string? TransactionRef, IncomingFile? Proof);
