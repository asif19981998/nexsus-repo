using Nexus.Domain.Abstractions;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities.Internships;

/// <summary>
/// An intake of interns: the Commission's own, or one institution's batch when <see cref="InstitutionId"/> is set.
/// Whoever opens it chooses its seats and monthly allowance; a year can have any number of batches.
/// </summary>
public class InternshipBatch : Entity<long>
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public int Year { get; set; }
    public BatchStatus Status { get; set; } = BatchStatus.Draft;
    public int Capacity { get; set; }
    public int DurationMonths { get; set; }

    /// <summary>What each intern of this batch earns in a full month, in BDT, excluding VAT and tax (cl.10). Set by whoever opens the batch.</summary>
    public required decimal MonthlyAllowance { get; set; }
    public DateOnly ApplyFrom { get; set; }
    public DateOnly ApplyTo { get; set; }
    public DateOnly StartDate { get; set; }
    public string? Note { get; set; }

    /// <summary>
    /// The institution that opened this batch for its own students; null for a batch made by the Commission.
    /// The interns still work in UGC departments, where the Commission places them.
    /// </summary>
    public long? InstitutionId { get; set; }
    public University? Institution { get; set; }

    /// <summary>The reason recorded while seats and batches per year had a limit (cl.6). Not set on new batches.</summary>
    public string? OverrideReason { get; set; }

    /// <summary>Which limits the override covers, one per line.</summary>
    public string? OverrideLimits { get; set; }
    public long? OverrideById { get; set; }
    public DateTime? OverrideAt { get; set; }

    public ICollection<InternshipApplication> Applications { get; set; } = new List<InternshipApplication>();
}
