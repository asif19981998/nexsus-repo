namespace Nexus.Application.Dtos.Institutions;

/// <summary>One row of the institutions list. Waiting: files its account still has to review. AccountToApprove: its new account waits for approval.</summary>
public sealed record InstitutionListItemDto(
    long Id, string Name, string? NameBn, string? ShortName, bool IsPublic, bool IsActive,
    bool HasActiveAccount, string? AccountEmail, int Waiting, bool AccountToApprove);

/// <summary>RequestedBy: who asked for an account that still waits for approval.</summary>
public sealed record InstitutionAccountDto(
    long Id, string FullName, string Email, string? Phone, string? Designation, bool IsActive, DateTime CreatedAt,
    bool AwaitingApproval, long? RequestedById, string? RequestedBy);

/// <summary>Accounts: at most one is active or waiting for approval; the others are deactivated.</summary>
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

/// <summary>The one account of an institution. It does everything there. It works once another person approves it.</summary>
public sealed class InstitutionAccountRequest
{
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Designation { get; set; }
}

/// <summary>A new institution with its account, made together.</summary>
public sealed class CreateInstitutionRequest : InstitutionRequest
{
    public InstitutionAccountRequest? Account { get; set; }
}

public sealed class SetInstitutionActiveRequest
{
    public bool IsActive { get; set; }
}
