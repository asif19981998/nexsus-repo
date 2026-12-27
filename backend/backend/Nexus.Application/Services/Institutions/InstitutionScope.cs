using Nexus.Application.Data;
using Nexus.Application.Security;
using Nexus.Domain.Entities.Setup;

namespace Nexus.Application.Services.Institutions;

/// <summary>Read once per request (this service is scoped).</summary>
public sealed class InstitutionScope(IUnitOfWork uow, ICurrentUserService me) : IInstitutionScope
{
    private bool _loaded;
    private University? _institution;

    public async Task<University?> GetAsync()
    {
        if (_loaded) return _institution;
        // An Institution account without an active institution is refused, not treated as the Commission.
        if (await uow.Users.GetRoleNameAsync(me.RequireUserId()) == Roles.Institution)
            _institution = await InstitutionStudentService.InstitutionOfAsync(uow, me);
        _loaded = true;
        return _institution;
    }

    public async Task<long?> IdAsync() => (await GetAsync())?.Id;

    public async Task<bool> CoversAsync(long? institutionId) => await IdAsync() is not { } mine || institutionId == mine;
}
