using Nexus.Application.Rules;

namespace Nexus.Application.Dtos.Exchange;

public sealed record ExchangeProposalDto(
    long Id, string Institution, string LecturerName, string LecturerExpertise, string LecturerCountry, bool? IsDiaspora, string? CvFileName, string? CvUrl,
    string Topic, string? Outline, string? Purpose, string? Audience, int? StudentCount, string? Mode, DateOnly? StartDate, DateOnly? EndDate,
    int ClassCount, decimal HoursPerClass, decimal TotalHours, int Amount, string? Note,
    string Status, int Revision, DateTime SentAt, DateTime? DecidedAt, string? DecidedByName, string? RejectReason,
    DateTime? PaidAt, string? PaidByName, PaymentInfo? Payment);

/// <summary>The form's fields. The lecturer's CV comes beside them as a file.</summary>
public sealed class ExchangeProposalRequest
{
    public string? LecturerName { get; set; }
    public string? LecturerExpertise { get; set; }
    public string? LecturerCountry { get; set; }
    public bool? IsDiaspora { get; set; }
    public string? Topic { get; set; }
    public string? Outline { get; set; }
    public string? Purpose { get; set; }
    public string? Audience { get; set; }
    public int? StudentCount { get; set; }

    /// <summary>Online, InPerson or Both.</summary>
    public string? Mode { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public int? ClassCount { get; set; }
    public decimal? HoursPerClass { get; set; }
    public int? Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>The Commission's decision on the revision it read.</summary>
public sealed class ExchangeDecisionRequest
{
    public int Revision { get; set; }

    /// <summary>Rejecting only, and required then.</summary>
    public string? Reason { get; set; }
}
