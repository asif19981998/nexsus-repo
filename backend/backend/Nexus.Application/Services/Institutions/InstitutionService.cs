using System.Net.Mail;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Institutions;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Users;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;

namespace Nexus.Application.Services.Institutions;

public interface IInstitutionService
{
    Task<List<InstitutionListItemDto>> ListAsync(string? search);
    Task<InstitutionDetailDto> GetAsync(long id);

    /// <summary>Registers an institution together with its primary account (role Institution). Both or neither are saved.</summary>
    Task<InstitutionDetailDto> CreateAsync(CreateInstitutionRequest request);

    Task<InstitutionDetailDto> UpdateAsync(long id, InstitutionRequest request);

    /// <summary>An inactive institution leaves the university list and hands its waiting files back to the Commission.</summary>
    Task<InstitutionDetailDto> SetActiveAsync(long id, bool isActive);

    /// <summary>Another account for the institution (a second verifier).</summary>
    Task<InstitutionDetailDto> AddAccountAsync(long id, InstitutionAccountRequest request);
}

/// <summary>
/// Institutions are the universities on the list (<see cref="University"/>). Registering one with an account makes that
/// institution, not the Commission, verify the university-issued documents of students whose main education is there.
/// </summary>
public sealed class InstitutionService(IUnitOfWork uow, IUserService users, IAuditService audit) : IInstitutionService
{
    public async Task<List<InstitutionListItemDto>> ListAsync(string? search)
    {
        var all = await uow.Universities.ListAsync(activeOnly: false);
        var accounts = (await uow.Users.ListAllInstitutionAccountsAsync()).ToLookup(u => u.InstitutionId!.Value);
        var waiting = await uow.Documents.CountWaitingByInstitutionAsync();
        var s = search?.Trim();
        return all
            // Only institutions created here (they always have an account); bare rows from older data are not institutions.
            .Where(u => accounts[u.Id].Any())
            .Where(u => string.IsNullOrEmpty(s)
                || u.Name.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (u.ShortName?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)
                || (u.NameBn?.Contains(s) ?? false))
            .OrderBy(u => u.IsActive ? 0 : 1).ThenBy(u => u.Name)
            .Select(u =>
            {
                var list = accounts[u.Id].ToList();
                return new InstitutionListItemDto(u.Id, u.Name, u.NameBn, u.ShortName, u.IsPublic, u.IsActive,
                    list.Count, list.Count(a => a.IsActive), list.FirstOrDefault()?.Email, waiting.GetValueOrDefault(u.Id));
            })
            .ToList();
    }

    public async Task<InstitutionDetailDto> GetAsync(long id)
    {
        var u = await uow.Universities.GetByIdAsync(id) ?? throw new NotFoundException("Institution", id);
        var accounts = await uow.Users.ListInstitutionAccountsAsync(id);
        var waiting = (await uow.Documents.CountWaitingByInstitutionAsync()).GetValueOrDefault(id);
        return new InstitutionDetailDto(u.Id, u.Name, u.NameBn, u.ShortName, u.IsPublic, u.IsActive,
            u.Address, u.ContactEmail, u.ContactPhone, u.Website, waiting,
            accounts.Select((a, i) => new InstitutionAccountDto(a.Id, a.FullName, a.Email!, a.PhoneNumber, a.Designation, a.IsActive, i == 0, a.CreatedAt)).ToList());
    }

    public async Task<InstitutionDetailDto> CreateAsync(CreateInstitutionRequest r)
    {
        if (r.Account is null) throw new BadRequestException("Enter the primary account: the person who will verify documents.");

        // A row with this name but no account (from older data, which Soft Skill groups and education lines may point
        // at) becomes the institution, so nothing is duplicated and those links keep working.
        var name = r.Name?.Trim();
        var existing = (await uow.Universities.ListAsync(activeOnly: false))
            .FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null && (await uow.Users.ListInstitutionAccountsAsync(existing.Id)).Count > 0)
            throw new ConflictException("An institution with this name already exists.");
        var institution = existing is null ? new University { Name = "" } : await uow.Universities.GetByIdAsync(existing.Id) ?? throw new NotFoundException("Institution", existing.Id);
        await ApplyAsync(institution, r, existing?.Id);
        institution.IsActive = true;

        // The institution and its first account are saved together: a bad email or password leaves nothing behind.
        await using var tx = await uow.BeginTransactionAsync();
        if (existing is null) await uow.Universities.AddAsync(institution);
        await audit.LogAsync("institution.create", "University", existing?.Id, existing is null ? institution.Name : $"{institution.Name} (existing list entry)");
        await uow.SaveChangesAsync();
        await CreateAccountAsync(institution, r.Account);
        await tx.CommitAsync();
        return await GetAsync(institution.Id);
    }

    public async Task<InstitutionDetailDto> UpdateAsync(long id, InstitutionRequest r)
    {
        var institution = await uow.Universities.GetByIdAsync(id) ?? throw new NotFoundException("Institution", id);
        await ApplyAsync(institution, r, id);
        await audit.LogAsync("institution.update", "University", id, institution.Name);
        await uow.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<InstitutionDetailDto> SetActiveAsync(long id, bool isActive)
    {
        var institution = await uow.Universities.GetByIdAsync(id) ?? throw new NotFoundException("Institution", id);
        institution.IsActive = isActive;
        await audit.LogAsync(isActive ? "institution.activate" : "institution.deactivate", "University", id, institution.Name);
        await uow.SaveChangesAsync();
        await uow.Documents.RerouteWaitingAsync(institutionId: id);
        return await GetAsync(id);
    }

    public async Task<InstitutionDetailDto> AddAccountAsync(long id, InstitutionAccountRequest r)
    {
        var institution = await uow.Universities.GetByIdAsync(id) ?? throw new NotFoundException("Institution", id);
        if (!institution.IsActive) throw new BadRequestException("Activate the institution before adding accounts.");
        await CreateAccountAsync(institution, r);
        return await GetAsync(id);
    }

    // ---------- helpers ----------

    /// <summary>Through the user service, so the account gets the same checks, audit row and welcome email as any other.</summary>
    private Task<UserDetailDto> CreateAccountAsync(University institution, InstitutionAccountRequest a) =>
        users.CreateAsync(new CreateUserRequest
        {
            FullName = a.FullName,
            Email = a.Email,
            Phone = a.Phone,
            Password = a.Password,
            Designation = string.IsNullOrWhiteSpace(a.Designation) ? $"Document verification, {institution.ShortName ?? institution.Name}" : a.Designation,
            Role = Roles.Institution,
            InstitutionId = institution.Id,
        });

    private async Task ApplyAsync(University u, InstitutionRequest r, long? id)
    {
        var name = Text(r.Name, "Name", University.MaxNameLength, required: true)!;
        var all = await uow.Universities.ListAsync(activeOnly: false);
        if (all.Any(x => x.Id != id && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException("An institution with this name already exists.");
        var shortName = Text(r.ShortName, "Short name", University.MaxShortNameLength);
        if (shortName is not null && all.Any(x => x.Id != id && string.Equals(x.ShortName, shortName, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException("Another institution already uses this short name.");

        var email = Text(r.ContactEmail, "Contact email", 256);
        if (email is not null && (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email))
            throw new BadRequestException("Enter a valid contact email.");

        u.Name = name;
        u.NameBn = Text(r.NameBn, "Name in Bangla", University.MaxNameLength);
        u.ShortName = shortName;
        u.IsPublic = r.IsPublic;
        u.Address = Text(r.Address, "Address", University.MaxContactLength);
        u.ContactEmail = email;
        u.ContactPhone = Text(r.ContactPhone, "Contact phone", 30);
        u.Website = Text(r.Website, "Website", University.MaxContactLength);
        if (id is null) u.SortOrder = all.Count == 0 ? 1 : all.Max(x => x.SortOrder) + 1;
    }

    private static string? Text(string? value, string label, int max, bool required = false)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v))
        {
            if (required) throw new BadRequestException($"Enter the {label.ToLowerInvariant()}.");
            return null;
        }
        if (v.Length > max) throw new BadRequestException($"{label} can be at most {max} characters.");
        return v;
    }
}
