namespace Nexus.Application.Dtos.Institutions;

/// <summary>One row of the institutions list. Waiting: files its accounts still have to review.</summary>
public sealed record InstitutionListItemDto(
    long Id, string Name, string? NameBn, string? ShortName, bool IsPublic, bool IsActive,
    int Accounts, int ActiveAccounts, string? PrimaryAccountEmail, int Waiting);

public sealed record InstitutionAccountDto(
    long Id, string FullName, string Email, string? Phone, string? Designation, bool IsActive, bool IsPrimary, DateTime CreatedAt);

public sealed record InstitutionDetailDto(
    long Id, string Name, string? NameBn, string? ShortName, bool IsPublic, bool IsActive,
    string? Address, string? ContactEmail, string? ContactPhone, string? Website,
    int Waiting, IReadOnlyList<InstitutionAccountDto> Accounts);

/// <summary>The institution's own details.</summary>
public class InstitutionRequest
{
    public string? Name { get; set; }
    public string? NameBn { get; set; }
    public string? ShortName { get; set; }

    /// <summary>Public university under the Commission (Soft Skill reads it); false for a private university.</summary>
    public bool IsPublic { get; set; }
    public string? Address { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Website { get; set; }
}

/// <summary>An Institution account: a person at the institution who verifies its students' documents.</summary>
public sealed class InstitutionAccountRequest
{
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Designation { get; set; }

    /// <summary>The initial password; it is emailed with the sign-in details.</summary>
    public string? Password { get; set; }
}

/// <summary>A new institution with its primary account, made together.</summary>
public sealed class CreateInstitutionRequest : InstitutionRequest
{
    public InstitutionAccountRequest? Account { get; set; }
}

public sealed class SetInstitutionActiveRequest
{
    public bool IsActive { get; set; }
}
