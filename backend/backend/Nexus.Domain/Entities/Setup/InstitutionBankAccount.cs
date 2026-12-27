using Nexus.Domain.Abstractions;

namespace Nexus.Domain.Entities.Setup;

/// <summary>
/// The bank account the Commission sends an institution's money to. One per institution, set by the institution. A payment
/// copies it, so a later change never rewrites where an earlier payment went.
/// </summary>
public class InstitutionBankAccount : Entity<long>
{
    /// <summary>Shorter than on a person's account, so that the whole account fits what a payment keeps of it (300).</summary>
    public const int MaxTextLength = 80;

    public long InstitutionId { get; set; }
    public University Institution { get; set; } = default!;

    public required string AccountName { get; set; }
    public required string AccountNumber { get; set; }
    public required string BankName { get; set; }
    public required string BranchName { get; set; }
    public required string RoutingNumber { get; set; }
}
