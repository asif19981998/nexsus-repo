using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Users;

namespace Nexus.Application.Dtos.Institutions;

/// <summary>The batch a student is in, or has applied to, in one programme.</summary>
public sealed record StudentProgrammeDto(string BatchName, string Status);

/// <summary>
/// One of an institution's students. Education fields come from the main line. Documents counts current files.
/// Internship and SoftSkill are null when the student has no application there, or only rejected, withdrawn or terminated ones.
/// </summary>
public sealed record InstitutionStudentListItemDto(
    long Id, string FullName, string Email, string? Phone, bool IsActive, string? Programme, string? Level, string? StudyStatus,
    int? CurrentYear, string? ResultMonth, bool IdentityVerified, int Documents, int Verified, int Waiting, DateTime CreatedAt,
    StudentProgrammeDto? Internship, StudentProgrammeDto? SoftSkill);

public sealed record InstitutionStudentListDto(long InstitutionId, string Institution, IReadOnlyList<InstitutionStudentListItemDto> Items);

/// <summary>A student with everything a programme checks before they can apply. MainLocked: an application in progress relies on the main line.</summary>
public sealed record InstitutionStudentDto(
    long Id, string FullName, string Email, string? Phone, string Institution, bool IdentityVerified, bool MainLocked,
    IReadOnlyList<EducationDto> Educations, IReadOnlyList<MyDocumentDto> Documents, IReadOnlyList<ModuleChecklistDto> Checklists);

/// <summary>A student account made by the institution. The education line is the main one and is always at this institution.</summary>
public sealed class CreateInstitutionStudentRequest
{
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }

    /// <summary>The initial password; it is emailed with the sign-in details.</summary>
    public string? Password { get; set; }
    public EducationRequest? Education { get; set; }
}
