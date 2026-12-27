using Microsoft.EntityFrameworkCore;
using Nexus.Application.Data;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Common;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;

namespace Nexus.Infrastructure;

public class UnitOfWork(
    NexusDbContext ctx,
    IInternshipBatchRepository batches,
    IInternshipApplicationRepository applications,
    ISetupRepository setup,
    IUserRepository users,
    IPermissionRepository permissions,
    INotificationRepository notifications,
    IRepository<EmailMessage> emails,
    IRepository<StudentProfile> studentProfiles,
    IRepository<Education> educations,
    IRepository<Holiday> holidays,
    IRepository<Department> departments,
    IRepository<DocumentType> documentTypes,
    IDocumentRepository documents,
    IUniversityRepository universities,
    IRepository<TrainerProfile> trainerProfiles,
    ISoftSkillSetupRepository softSkillSetup,
    ISoftSkillBatchRepository softSkillBatches,
    ISoftSkillUniversityGroupRepository softSkillUniversityGroups,
    ISoftSkillApplicationRepository softSkillApplications,
    ISoftSkillTrainerRepository softSkillTrainers,
    ISoftSkillTraineeRepository softSkillTrainees,
    ISoftSkillVisitRepository softSkillVisits,
    ISoftSkillHonorariumRepository softSkillHonoraria,
    IExchangeProposalRepository exchangeProposals) : IUnitOfWork
{
    public IInternshipBatchRepository Batches => batches;
    public IInternshipApplicationRepository Applications => applications;
    public ISetupRepository Setup => setup;
    public IUserRepository Users => users;
    public IPermissionRepository Permissions => permissions;
    public INotificationRepository Notifications => notifications;
    public IRepository<EmailMessage> Emails => emails;
    public IRepository<StudentProfile> StudentProfiles => studentProfiles;
    public IRepository<Education> Educations => educations;
    public IRepository<Holiday> Holidays => holidays;
    public IRepository<Department> Departments => departments;
    public IRepository<DocumentType> DocumentTypes => documentTypes;
    public IDocumentRepository Documents => documents;

    public IUniversityRepository Universities => universities;
    public IRepository<TrainerProfile> TrainerProfiles => trainerProfiles;

    public ISoftSkillSetupRepository SoftSkillSetup => softSkillSetup;
    public ISoftSkillBatchRepository SoftSkillBatches => softSkillBatches;
    public ISoftSkillUniversityGroupRepository SoftSkillUniversityGroups => softSkillUniversityGroups;
    public ISoftSkillApplicationRepository SoftSkillApplications => softSkillApplications;
    public ISoftSkillTrainerRepository SoftSkillTrainers => softSkillTrainers;
    public ISoftSkillTraineeRepository SoftSkillTrainees => softSkillTrainees;
    public ISoftSkillVisitRepository SoftSkillVisits => softSkillVisits;
    public ISoftSkillHonorariumRepository SoftSkillHonoraria => softSkillHonoraria;

    public IExchangeProposalRepository ExchangeProposals => exchangeProposals;

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await ctx.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Someone else changed this at the same moment. Load it again and check before you continue.");
        }
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync() => new Transaction(await ctx.Database.BeginTransactionAsync());

    private sealed class Transaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction inner) : IUnitOfWorkTransaction
    {
        public Task CommitAsync() => inner.CommitAsync();
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
