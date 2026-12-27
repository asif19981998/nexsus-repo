using Microsoft.EntityFrameworkCore;
using Nexus.Application.Data;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Repositories;

public class DocumentRepository(NexusDbContext ctx) : BaseRepository<UserDocument>(ctx), IDocumentRepository
{
    public Task<List<UserDocument>> ListCurrentForUserAsync(long userId) =>
        Set.AsNoTracking()
            .Include(d => d.DocumentType)
            .Include(d => d.ReviewerInstitution)
            .Where(d => d.UserId == userId && d.IsCurrent)
            .OrderBy(d => d.DocumentType.Category).ThenBy(d => d.DocumentType.SortOrder)
            .ToListAsync();

    public Task<List<UserDocument>> ListCurrentForUsersAsync(IReadOnlyCollection<long> userIds) =>
        Set.AsNoTracking()
            .Include(d => d.DocumentType)
            .Include(d => d.ReviewerInstitution)
            .Where(d => userIds.Contains(d.UserId) && d.IsCurrent)
            .ToListAsync();

    public Task<UserDocument?> GetCurrentTrackedAsync(long userId, long documentTypeId) =>
        Set.FirstOrDefaultAsync(d => d.UserId == userId && d.DocumentTypeId == documentTypeId && d.IsCurrent);

    public Task<List<ModuleDocumentRequirement>> ListRequirementsAsync(string? module = null) =>
        Ctx.ModuleDocumentRequirements.AsNoTracking()
            .Include(r => r.DocumentType)
            .Where(r => module == null || r.Module == module)
            .OrderBy(r => r.Module).ThenBy(r => r.SortOrder).ThenBy(r => r.Id)
            .ToListAsync();

    public Task<bool> IsAttachedAsync(long userDocumentId) => Ctx.ApplicationDocuments.AnyAsync(a => a.UserDocumentId == userDocumentId);

    public Task<bool> IsAttachedToAsync(long userDocumentId, IReadOnlyCollection<string> modules, long? institutionId) =>
        Ctx.ApplicationDocuments.AnyAsync(a => a.UserDocumentId == userDocumentId && modules.Contains(a.Module) && (institutionId == null
            || (a.Module == Modules.Internship && Ctx.InternshipApplications.Any(app => app.Id == a.ApplicationId && app.Batch.InstitutionId == institutionId))
            || (a.Module == Modules.SoftSkill && Ctx.SoftSkillApplications.Any(app => app.Id == a.ApplicationId && app.Batch.InstitutionId == institutionId))
            || (a.Module == Modules.SoftSkillTrainer && Ctx.SoftSkillTrainers.Any(t => t.Id == a.ApplicationId && t.UniversityId == institutionId))));

    public async Task<bool> IsAttachedToLiveApplicationAsync(long userDocumentId, IReadOnlyCollection<ApplicationStatus> liveStatuses)
    {
        var attachments = Ctx.ApplicationDocuments.Where(a => a.UserDocumentId == userDocumentId);
        return await attachments.AnyAsync(a =>
            (a.Module == Modules.Internship && Ctx.InternshipApplications.Any(app => app.Id == a.ApplicationId && liveStatuses.Contains(app.Status)))
            || (a.Module == Modules.SoftSkill && Ctx.SoftSkillApplications.Any(app => app.Id == a.ApplicationId && liveStatuses.Contains(app.Status)))
            || (a.Module == Modules.SoftSkillTrainer && Ctx.SoftSkillTrainers.Any(t => t.Id == a.ApplicationId && t.Status == TrainerStatus.Submitted)));
    }

    public Task<List<UserDocument>> ListAttachedAsync(string module, long applicationId) =>
        Set.AsNoTracking()
            .Include(d => d.DocumentType)
            .Where(d => Ctx.ApplicationDocuments.Any(a => a.Module == module && a.ApplicationId == applicationId && a.UserDocumentId == d.Id))
            .OrderBy(d => d.DocumentType.Category).ThenBy(d => d.DocumentType.SortOrder)
            .ToListAsync();

    public async Task AttachAsync(ApplicationDocument attachment) => await Ctx.ApplicationDocuments.AddAsync(attachment);

    // ---------- institution review ----------

    /// <summary>Institutions that can review now: active, with an active account holding the review permission.</summary>
    private IQueryable<long> ReviewingInstitutionIds()
    {
        var duties = Duties.With(Roles.Institution, Permissions.InstitutionDocumentsReview);
        return from u in Ctx.Users
        join ur in Ctx.UserRoles on u.Id equals ur.UserId
        join rp in Ctx.RolePermissions on ur.RoleId equals rp.RoleId
        where u.IsActive && u.InstitutionId != null && rp.Permission.Code == Permissions.InstitutionDocumentsReview
              && duties.Contains(u.Duty)
              && Ctx.Universities.Any(x => x.Id == u.InstitutionId && x.IsActive)
        select u.InstitutionId!.Value;
    }

    public Task<long?> InstitutionReviewerForAsync(long userId)
    {
        var reviewing = ReviewingInstitutionIds();
        return Ctx.Educations
            .Where(e => e.UserId == userId && e.IsMain && e.UniversityId != null && reviewing.Contains(e.UniversityId!.Value)
                && Ctx.StudentProfiles.Any(p => p.UserId == userId))
            .Select(e => e.UniversityId)
            .FirstOrDefaultAsync();
    }

    public Task<int> RerouteWaitingAsync(long? institutionId = null, long? userId = null)
    {
        var reviewing = ReviewingInstitutionIds();
        var q = Set.Where(d => d.IsCurrent && d.Status == DocumentStatus.Submitted && d.DocumentType.ReviewedByInstitution);
        if (userId is { } uid) q = q.Where(d => d.UserId == uid);
        if (institutionId is { } iid)
            q = q.Where(d => d.ReviewerInstitutionId == iid || Ctx.Educations.Any(e => e.UserId == d.UserId && e.IsMain && e.UniversityId == iid));
        return q.ExecuteUpdateAsync(set => set.SetProperty(d => d.ReviewerInstitutionId, d =>
            Ctx.Educations
                .Where(e => e.UserId == d.UserId && e.IsMain && e.UniversityId != null && reviewing.Contains(e.UniversityId!.Value)
                    && Ctx.StudentProfiles.Any(p => p.UserId == e.UserId))
                .Select(e => e.UniversityId)
                .FirstOrDefault()));
    }

    public Task<int> ReopenAcademicAsync(long userId) =>
        Set.Where(d => d.UserId == userId && d.IsCurrent && d.Status == DocumentStatus.Verified
                && d.DocumentType.ReviewedByInstitution && d.DocumentType.Category == DocumentCategory.Academic)
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.Status, DocumentStatus.Submitted)
                .SetProperty(d => d.ReviewedAt, (DateTime?)null)
                .SetProperty(d => d.ReviewedById, (long?)null)
                .SetProperty(d => d.ReviewedByName, (string?)null));

    public Task<Dictionary<long, int>> CountWaitingByInstitutionAsync() =>
        Set.Where(d => d.IsCurrent && d.Status == DocumentStatus.Submitted && d.ReviewerInstitutionId != null)
            .GroupBy(d => d.ReviewerInstitutionId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

    public Task<List<UserDocument>> ListForInstitutionAsync(long institutionId, DocumentStatus? status) =>
        Set.AsNoTracking()
            .Include(d => d.DocumentType)
            .Include(d => d.User).ThenInclude(u => u.Educations)
            .Where(d => d.ReviewerInstitutionId == institutionId && d.IsCurrent && (status == null || d.Status == status))
            .OrderBy(d => d.Status == DocumentStatus.Submitted ? 0 : 1)
            .ThenByDescending(d => d.Status == DocumentStatus.Submitted ? d.CreatedAt : d.ReviewedAt)
            .Take(500)
            .ToListAsync();
}
