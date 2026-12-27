using Microsoft.EntityFrameworkCore;
using Nexus.Application.Data;
using Nexus.Application.Security;
using Nexus.Domain.Entities.Common;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Repositories;

public class UserRepository(NexusDbContext ctx) : IUserRepository
{
    private IQueryable<string?> RoleOf(long userId) =>
        ctx.UserRoles.Where(ur => ur.UserId == userId).Join(ctx.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name);

    public async Task<List<UserWithRole>> ListAsync(string? role, string? search, bool toReviewOnly = false)
    {
        var q = ctx.Users.AsNoTracking()
            .Include(u => u.Department)
            .Include(u => u.Institution)
            .Include(u => u.StudentProfile)
            .Include(u => u.Educations)
            .Select(u => new
            {
                User = u,
                Role = ctx.UserRoles.Where(ur => ur.UserId == u.Id).Join(ctx.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name).FirstOrDefault(),
                Documents = ctx.Set<UserDocument>().Count(d => d.UserId == u.Id && d.IsCurrent),
                // The Commission's queue: files routed to an institution are that institution's to review.
                ToReview = ctx.Set<UserDocument>().Count(d => d.UserId == u.Id && d.IsCurrent && d.Status == DocumentStatus.Submitted && d.ReviewerInstitutionId == null),
                WaitingSince = ctx.Set<UserDocument>()
                    .Where(d => d.UserId == u.Id && d.IsCurrent && d.Status == DocumentStatus.Submitted && d.ReviewerInstitutionId == null)
                    .Min(d => (DateTime?)d.CreatedAt),
            });

        if (toReviewOnly) q = q.Where(x => x.ToReview > 0);
        if (!string.IsNullOrWhiteSpace(role)) q = q.Where(x => x.Role == role);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(x => x.User.FullName.Contains(s) || x.User.Email!.Contains(s));
        }

        // Newest first. Seeded users share a CreatedAt, so the id breaks the tie.
        var rows = await q.OrderByDescending(x => x.User.CreatedAt).ThenByDescending(x => x.User.Id).ToListAsync();
        return rows.Select(x => new UserWithRole(x.User, x.Role, x.Documents, x.ToReview, x.WaitingSince)).ToList();
    }

    public async Task<UserWithRole?> GetAsync(long id)
    {
        var row = await ctx.Users.AsNoTracking()
            .Include(u => u.Department)
            .Include(u => u.Institution)
            .Include(u => u.StudentProfile)
            .Include(u => u.Educations)
            .Where(u => u.Id == id)
            .Select(u => new { User = u, Role = ctx.UserRoles.Where(ur => ur.UserId == u.Id).Join(ctx.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name).FirstOrDefault() })
            .FirstOrDefaultAsync();
        return row is null ? null : new UserWithRole(row.User, row.Role);
    }

    public Task<User?> GetTrackedWithProfileAsync(long id) =>
        ctx.Users.Include(u => u.StudentProfile).Include(u => u.Educations).FirstOrDefaultAsync(u => u.Id == id);

    public Task<List<User>> ListMentorsAsync() =>
        ctx.Users.AsNoTracking()
            .Include(u => u.Department)
            .Where(u => u.IsActive && ctx.UserRoles.Any(ur => ur.UserId == u.Id && ctx.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Mentor)))
            .OrderBy(u => u.FullName)
            .ToListAsync();

    public Task<string?> GetRoleNameAsync(long userId) => RoleOf(userId).FirstOrDefaultAsync();

    public Task<List<Role>> ListRolesAsync() => ctx.Roles.AsNoTracking().OrderBy(r => r.Id).ToListAsync();

    public Task<List<long>> ListIdsWithPermissionAsync(string permission, long? institutionId)
    {
        var commission = Duties.With(Roles.Admin, permission);
        var institution = Duties.With(Roles.Institution, permission);
        return (from ur in ctx.UserRoles
         join r in ctx.Roles on ur.RoleId equals r.Id
         join rp in ctx.RolePermissions on ur.RoleId equals rp.RoleId
         join u in ctx.Users on ur.UserId equals u.Id
         where rp.Permission.Code == permission && u.IsActive
             && ((r.Name != Roles.Admin && r.Name != Roles.Institution)
                 || (r.Name == Roles.Admin && commission.Contains(u.Duty))
                 || (r.Name == Roles.Institution && u.InstitutionId == institutionId && institution.Contains(u.Duty)))
         select u.Id).Distinct().ToListAsync();
    }

    public async Task<bool> IsPayeeOfInstitutionAsync(long userId, long institutionId) =>
        await ctx.InternshipApplications.AnyAsync(a => a.StudentId == userId && a.Internship != null && a.Batch.InstitutionId == institutionId)
        || await ctx.SoftSkillTrainees.AnyAsync(t => t.Application.StudentId == userId && t.UniversityGroup.Batch.InstitutionId == institutionId)
        || await ctx.SoftSkillSessions.AnyAsync(s => s.TrainerId == userId && s.UniversityGroup.Batch.InstitutionId == institutionId)
        || await ctx.SoftSkillUniversityGroups.AnyAsync(g => g.CoordinatorId == userId && g.Batch.InstitutionId == institutionId)
        || await ctx.SoftSkillMonitoringVisits.AnyAsync(v => v.MonitorId == userId && v.UniversityGroup.Batch.InstitutionId == institutionId);

    public async Task<(string Email, string FullName)?> GetContactAsync(long userId)
    {
        var u = await ctx.Users.AsNoTracking()
            .Where(x => x.Id == userId && x.IsActive && x.Email != null)
            .Select(x => new { x.Email, x.FullName })
            .FirstOrDefaultAsync();
        return u is null ? null : (u.Email!, u.FullName);
    }

    public Task<List<long>> ListInstitutionReviewerIdsAsync(long institutionId)
    {
        var duties = Duties.With(Roles.Institution, Permissions.InstitutionDocumentsReview);
        return (from ur in ctx.UserRoles
         join rp in ctx.RolePermissions on ur.RoleId equals rp.RoleId
         join u in ctx.Users on ur.UserId equals u.Id
         where rp.Permission.Code == Permissions.InstitutionDocumentsReview && u.IsActive && u.InstitutionId == institutionId
             && duties.Contains(u.Duty)
         select u.Id).Distinct().ToListAsync();
    }

    public Task<long?> GetInstitutionIdAsync(long userId) =>
        ctx.Users.Where(u => u.Id == userId).Select(u => u.InstitutionId).FirstOrDefaultAsync();

    public async Task<List<InstitutionStudentRow>> ListStudentsOfInstitutionAsync(long institutionId, string? search, IReadOnlyCollection<long>? ids = null)
    {
        var q = ctx.Users.AsNoTracking()
            .Include(u => u.StudentProfile)
            .Include(u => u.Educations)
            .Where(u => u.StudentProfile != null && u.Educations.Any(e => e.IsMain && e.UniversityId == institutionId));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(u => u.FullName.Contains(s) || u.Email!.Contains(s) || u.PhoneNumber!.Contains(s));
        }
        if (ids is not null) q = q.Where(u => ids.Contains(u.Id));
        var rows = await q.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id)
            .Select(u => new
            {
                User = u,
                Documents = ctx.UserDocuments.Count(d => d.UserId == u.Id && d.IsCurrent),
                Verified = ctx.UserDocuments.Count(d => d.UserId == u.Id && d.IsCurrent && d.Status == DocumentStatus.Verified),
                Waiting = ctx.UserDocuments.Count(d => d.UserId == u.Id && d.IsCurrent && d.Status == DocumentStatus.Submitted),
            })
            .Take(500)
            .ToListAsync();
        return rows.Select(x => new InstitutionStudentRow(x.User, x.Documents, x.Verified, x.Waiting)).ToList();
    }

    public Task<bool> IsStudentOfInstitutionAsync(long userId, long institutionId) =>
        ctx.Educations.AnyAsync(e => e.UserId == userId && e.IsMain && e.UniversityId == institutionId
            && ctx.StudentProfiles.Any(p => p.UserId == userId));

    public Task<List<User>> ListAllInstitutionAccountsAsync() =>
        ctx.Users.AsNoTracking().Where(u => u.InstitutionId != null).OrderBy(u => u.CreatedAt).ThenBy(u => u.Id).ToListAsync();

    public Task<List<User>> ListInstitutionAccountsAsync(long institutionId) =>
        ctx.Users.AsNoTracking().Where(u => u.InstitutionId == institutionId).OrderBy(u => u.CreatedAt).ThenBy(u => u.Id).ToListAsync();

    public async Task<List<UserWithRole>> ListAwaitingApprovalAsync()
    {
        var rows = await ctx.Users.AsNoTracking()
            .Include(u => u.Institution)
            .Where(u => u.AwaitingApproval)
            .OrderBy(u => u.CreatedAt).ThenBy(u => u.Id)
            .Select(u => new { User = u, Role = ctx.UserRoles.Where(ur => ur.UserId == u.Id).Join(ctx.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name).FirstOrDefault() })
            .ToListAsync();
        return rows.Select(x => new UserWithRole(x.User, x.Role)).ToList();
    }

    public Task<bool> HasOtherAdminAsync(long userId) =>
        ctx.Users.AnyAsync(u => u.Id != userId && u.PasswordHash != null
            && ctx.UserRoles.Any(ur => ur.UserId == u.Id && ctx.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Admin)));

    public Task<Dictionary<long, string>> GetNamesAsync(IReadOnlyCollection<long> ids) =>
        ctx.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName);

    public Task<bool> PhoneExistsAsync(string phone) => ctx.Users.AnyAsync(u => u.PhoneNumber == phone);

    public async Task<(StudentProfile? Profile, Education? Main)> GetAcademicAsync(long userId)
    {
        var profile = await ctx.StudentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);
        var main = await ctx.Educations.AsNoTracking().Include(e => e.University).FirstOrDefaultAsync(e => e.UserId == userId && e.IsMain);
        return (profile, main);
    }

    public Task<List<Education>> ListEducationsAsync(long userId) =>
        ctx.Educations.AsNoTracking().Where(e => e.UserId == userId).OrderByDescending(e => e.Level).ThenByDescending(e => e.Id).ToListAsync();

    public Task<TrainerProfile?> GetTrainerProfileAsync(long userId) =>
        ctx.TrainerProfiles.AsNoTracking().Include(p => p.University).FirstOrDefaultAsync(p => p.UserId == userId);
}

public class PermissionRepository(NexusDbContext ctx) : IPermissionRepository
{
    public async Task<List<string>> GetCodesForUserAsync(long userId)
    {
        var codes = await (from ur in ctx.UserRoles
                           join rp in ctx.RolePermissions on ur.RoleId equals rp.RoleId
                           join u in ctx.Users on ur.UserId equals u.Id
                           where ur.UserId == userId && u.IsActive
                           select rp.Permission.Code).Distinct().ToListAsync();
        // An Admin or Institution account gets what its role holds and its duty covers.
        var account = await (from ur in ctx.UserRoles
                             join r in ctx.Roles on ur.RoleId equals r.Id
                             join u in ctx.Users on ur.UserId equals u.Id
                             where ur.UserId == userId
                             select new { Role = r.Name, u.Duty }).FirstOrDefaultAsync();
        return codes.Where(c => Duties.Allows(account?.Role, account?.Duty, c)).ToList();
    }
}

public class NotificationRepository(NexusDbContext ctx) : BaseRepository<Notification>(ctx), INotificationRepository
{
    public Task<List<Notification>> ListForUserAsync(long userId, int take) =>
        Set.AsNoTracking().Where(n => n.UserId == userId).OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(take).ToListAsync();

    public Task<int> UnreadCountAsync(long userId) => Set.CountAsync(n => n.UserId == userId && !n.IsRead);

    public Task MarkAllReadAsync(long userId) =>
        Set.Where(n => n.UserId == userId && !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
}
