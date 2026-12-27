using Nexus.Domain.Entities.Setup;

namespace Nexus.Application.Security;

/// <summary>
/// How far the caller's administration rights reach. The Commission's staff act on every batch; an Institution account
/// holds the same permissions but only for the batches its own institution opened. Every administration service asks here,
/// for lists and for single records; a record outside the scope is reported as missing.
/// </summary>
public interface IInstitutionScope
{
    /// <summary>The institution the caller is limited to; null for everyone who is not an Institution account.</summary>
    Task<University?> GetAsync();

    /// <summary>The id of <see cref="GetAsync"/>, for list filters. Null means no limit.</summary>
    Task<long?> IdAsync();

    /// <summary>Whether the caller may act on what belongs to this institution. Null: it is the Commission's.</summary>
    Task<bool> CoversAsync(long? institutionId);
}
