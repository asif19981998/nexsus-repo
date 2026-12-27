namespace Nexus.Application.Dtos.Institutions;

/// <summary>
/// A student of the institution who is not in the batch. Applied: they applied to this batch and wait for a decision.
/// Problems: why they cannot be assigned to this programme; empty when they can.
/// </summary>
public sealed record InstitutionBatchCandidateDto(
    long Id, string FullName, string Email, string? Programme, int? CurrentYear, bool Applied, IReadOnlyList<string> Problems);

/// <summary>Eligibility: who can join the batch's programme, in one line.</summary>
public sealed record InstitutionBatchCandidatesDto(string Eligibility, IReadOnlyList<InstitutionBatchCandidateDto> Students);

public sealed class AssignStudentsRequest
{
    public List<long> StudentIds { get; set; } = [];
}
