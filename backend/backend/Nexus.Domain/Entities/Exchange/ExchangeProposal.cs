using Nexus.Domain.Abstractions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities.Exchange;

/// <summary>
/// National and Diaspora Exchange Program: a course an outside lecturer takes at an institution, on the terms the two
/// agreed. The institution sends it to the Commission; once accepted it cannot change, and the Commission sends the amount to
/// the institution's bank account. Paying the lecturer is the institution's own business. Accepting is also the
/// payment's approval; unlike the other programmes' payments, the same person may then pay.
/// </summary>
public class ExchangeProposal : Entity<long>, IPaymentRecord
{
    public const int MaxTextLength = 150;
    public const int MaxNoteLength = 1000;
    public const int MaxOutlineLength = 4000;

    public long InstitutionId { get; set; }
    public University Institution { get; set; } = default!;

    public required string LecturerName { get; set; }

    /// <summary>Who the lecturer is: a teacher's post and university, or an expert's practical field. Not every lecturer teaches at an institution.</summary>
    public required string LecturerExpertise { get; set; }
    public required string LecturerCountry { get; set; }

    /// <summary>A Bangladeshi living abroad. This and the nullable course details below are optional.</summary>
    public bool? IsDiaspora { get; set; }

    /// <summary>The lecturer's CV, in private storage. Empty only on courses sent before a CV was required.</summary>
    public string? CvStoredName { get; set; }
    public string? CvFileName { get; set; }

    public required string Topic { get; set; }

    /// <summary>What each class covers.</summary>
    public string? Outline { get; set; }

    /// <summary>Why the institution needs the course and what the students gain.</summary>
    public string? Purpose { get; set; }

    /// <summary>Who the course is for, e.g. "CSE 4th year students".</summary>
    public string? Audience { get; set; }
    public int? StudentCount { get; set; }
    public ExchangeCourseMode? Mode { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public int ClassCount { get; set; }
    public decimal HoursPerClass { get; set; }
    public decimal TotalHours => ClassCount * HoursPerClass;

    /// <summary>What the lecturer charges for the whole course, in BDT.</summary>
    public int Amount { get; set; }
    public string? Note { get; set; }

    public ExchangeProposalStatus Status { get; set; } = ExchangeProposalStatus.Submitted;

    /// <summary>Goes up with every change. A decision names the one it was made on, so a changed course is never accepted unread.</summary>
    public int Revision { get; set; } = 1;
    public DateTime SentAt { get; set; }

    public DateTime? DecidedAt { get; set; }
    public string? DecidedByName { get; set; }
    public string? RejectReason { get; set; }

    public DateTime? PaidAt { get; set; }
    public string? PaidByName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public long? ApprovedById { get; set; }
    public string? ApprovedByName { get; set; }
    public int? ApprovedAmount { get; set; }
    public string? PaidVia { get; set; }
    public string? PaidTo { get; set; }
    public string? PaidToMasked { get; set; }
    public string? TransactionRef { get; set; }
    public string? ProofStoredName { get; set; }
    public string? ProofFileName { get; set; }
    public string? ProofContentType { get; set; }
}
