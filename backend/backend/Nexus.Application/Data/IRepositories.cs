using Nexus.Domain.Entities.Common;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Internships;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Data;

public interface IInternshipBatchRepository : IRepository<InternshipBatch>
{
    /// <summary>All batches with the institution that opened them, newest first (not tracked).</summary>
    /// <summary><paramref name="institutionId"/>: only the batches this institution opened. Null: every batch.</summary>
    Task<List<InternshipBatch>> ListAsync(long? institutionId = null);

    /// <summary>One batch with the institution that opened it, tracked for updates.</summary>
    Task<InternshipBatch?> GetWithInstitutionAsync(long id);

    /// <summary>Seats taken per batch id (Selected, Active, Completed, Certified, Not certified).</summary>
    Task<Dictionary<long, int>> TakenSeatsAsync();
    Task<int> TakenSeatsAsync(long batchId);

    /// <summary>One owner's batches in a year (null: the Commission's), cancelled ones too: used to number the next one.</summary>
    Task<int> CountInYearAsync(int year, long? institutionId = null);
}

public interface IInternshipApplicationRepository : IRepository<InternshipApplication>
{
    /// <summary>One application with its whole graph, tracked for updates.</summary>
    Task<InternshipApplication?> GetDetailAsync(long id);

    /// <summary>The student's most recent application with its whole graph, tracked.</summary>
    Task<InternshipApplication?> GetLatestForStudentAsync(long studentId);

    Task<List<ApplicationStatus>> GetStatusesForStudentAsync(long studentId);

    /// <summary>Every application of these students, without its content.</summary>
    Task<List<ApplicationRef>> ListRefsForStudentsAsync(IReadOnlyCollection<long> studentIds);

    /// <summary>A batch's applications in the given statuses, with history, tracked.</summary>
    Task<List<InternshipApplication>> ListTrackedForBatchAsync(long batchId, IReadOnlyCollection<ApplicationStatus> statuses);

    /// <summary>Applications for the admin list (no internship graph).</summary>
    Task<List<InternshipApplication>> ListAsync(long? batchId, ApplicationStatus? status, long? institutionId = null);

    /// <summary>Applications that became internships, with attendance, bills and report loaded. Filtered to one mentor when given.</summary>
    Task<List<InternshipApplication>> ListInternsAsync(IReadOnlyCollection<ApplicationStatus> statuses, long? mentorId, long? institutionId = null);

    /// <summary>Active interns of an institution (null: every intern), tracked, with only that day's attendance record loaded.</summary>
    Task<List<InternshipApplication>> ListActiveForDayAsync(DateOnly date, IReadOnlyCollection<long> ids, long? institutionId);

    Task<int> CountCertificatesInBatchAsync(long batchId);
}

public interface ISetupRepository
{
    Task<InternshipPolicy> GetPolicyAsync();

    /// <summary>The policy row, tracked for an update; added (unsaved) when the table is still empty.</summary>
    Task<InternshipPolicy> GetPolicyForUpdateAsync();
    Task<List<Department>> GetDepartmentsAsync(bool activeOnly);
    Task<List<EvaluationCriterion>> GetCriteriaAsync();
    Task<List<GradeBand>> GetGradeBandsAsync();
}

/// <summary>A user, the role name, and the current documents in their library (all, and those waiting for review).</summary>
/// <summary>A user with their role and document counts. <c>WaitingSince</c>: when the oldest file still waiting for review was uploaded.</summary>
public sealed record UserWithRole(User User, string? Role, int Documents = 0, int DocumentsToReview = 0, DateTime? WaitingSince = null);

/// <summary>A student of an institution with the counts of their current documents.</summary>
public sealed record InstitutionStudentRow(User User, int Documents, int Verified, int Waiting);

public interface IUserRepository
{
    /// <param name="toReviewOnly">Only users with at least one document waiting for review.</param>
    Task<List<UserWithRole>> ListAsync(string? role, string? search, bool toReviewOnly = false);
    Task<UserWithRole?> GetAsync(long id);
    Task<User?> GetTrackedWithProfileAsync(long id);
    Task<List<User>> ListMentorsAsync();
    Task<string?> GetRoleNameAsync(long userId);
    Task<List<Role>> ListRolesAsync();

    /// <summary>Email address and name of an active user, for sending email. Null when the user is missing, inactive or has no email.</summary>
    Task<(string Email, string FullName)?> GetContactAsync(long userId);

    /// <summary>
    /// Active users who hold the permission: their role has it and, on Admin and Institution accounts, their duty covers it.
    /// Of the Institution accounts only those of <paramref name="institutionId"/>. Used to address notifications.
    /// </summary>
    Task<List<long>> ListIdsWithPermissionAsync(string permission, long? institutionId);

    /// <summary>True when the institution's own batches owe or paid this person: an intern, trainee, trainer, coordinator or monitor.</summary>
    Task<bool> IsPayeeOfInstitutionAsync(long userId, long institutionId);

    /// <summary>Active accounts that review documents for this institution. Used to address notifications.</summary>
    Task<List<long>> ListInstitutionReviewerIdsAsync(long institutionId);

    /// <summary>The institution an Institution account works for; null for other accounts.</summary>
    Task<long?> GetInstitutionIdAsync(long userId);

    /// <summary>Student accounts whose main education line is at this institution, newest first, with education and identity (not tracked).</summary>
    Task<List<InstitutionStudentRow>> ListStudentsOfInstitutionAsync(long institutionId, string? search, IReadOnlyCollection<long>? ids = null);

    /// <summary>True when the user is a student whose main education line is at this institution.</summary>
    Task<bool> IsStudentOfInstitutionAsync(long userId, long institutionId);

    /// <summary>Every Institution account (not tracked), for the institutions list.</summary>
    Task<List<User>> ListAllInstitutionAccountsAsync();

    /// <summary>Every account of an institution, deactivated ones too, oldest first (not tracked).</summary>
    Task<List<User>> ListInstitutionAccountsAsync(long institutionId);

    /// <summary>New accounts nobody has approved yet, longest waiting first, with their institution (not tracked).</summary>
    Task<List<UserWithRole>> ListAwaitingApprovalAsync();

    /// <summary>True when an administrator other than this one has ever had a password, active or not.</summary>
    Task<bool> HasOtherAdminAsync(long userId);

    /// <summary>Full names by user id.</summary>
    Task<Dictionary<long, string>> GetNamesAsync(IReadOnlyCollection<long> ids);

    /// <summary>True when any user has this phone number (compared as stored).</summary>
    Task<bool> PhoneExistsAsync(string phone);

    /// <summary>What the cl.7 check needs: the student profile and the main education line (not tracked).</summary>
    Task<(StudentProfile? Profile, Education? Main)> GetAcademicAsync(long userId);

    /// <summary>The user's education lines, highest level first (not tracked).</summary>
    Task<List<Education>> ListEducationsAsync(long userId);

    /// <summary>The trainer profile with its university (not tracked); null for other roles.</summary>
    Task<TrainerProfile?> GetTrainerProfileAsync(long userId);
}

public interface IPermissionRepository
{
    Task<List<string>> GetCodesForUserAsync(long userId);
}

public interface INotificationRepository : IRepository<Notification>
{
    Task<List<Notification>> ListForUserAsync(long userId, int take);
    Task<int> UnreadCountAsync(long userId);
    Task MarkAllReadAsync(long userId);
}

/// <summary>Uploaded documents in people's libraries.</summary>
public interface IDocumentRepository : IRepository<UserDocument>
{
    /// <summary>The current version of each of the user's documents, with its type (not tracked).</summary>
    Task<List<UserDocument>> ListCurrentForUserAsync(long userId);

    /// <summary>The same for many users at once.</summary>
    Task<List<UserDocument>> ListCurrentForUsersAsync(IReadOnlyCollection<long> userIds);

    /// <summary>The user's current document of one type, tracked so it can be replaced.</summary>
    Task<UserDocument?> GetCurrentTrackedAsync(long userId, long documentTypeId);

    /// <summary>Checklist lines with their document types; all modules when <paramref name="module"/> is null.</summary>
    Task<List<ModuleDocumentRequirement>> ListRequirementsAsync(string? module = null);

    /// <summary>True when any application has this document version attached.</summary>
    Task<bool> IsAttachedAsync(long userDocumentId);

    /// <summary>
    /// True when this document version was sent with an application to one of these modules. <paramref name="institutionId"/>:
    /// only applications to its own batches, and its own teachers' trainer registrations.
    /// </summary>
    Task<bool> IsAttachedToAsync(long userDocumentId, IReadOnlyCollection<string> modules, long? institutionId);

    /// <summary>
    /// True when an application still in progress, in any module, has this document version attached: an internship or
    /// Soft Skill application in <paramref name="liveStatuses"/>, or a trainer registration waiting for a decision.
    /// </summary>
    Task<bool> IsAttachedToLiveApplicationAsync(long userDocumentId, IReadOnlyCollection<ApplicationStatus> liveStatuses);

    /// <summary>The document versions sent with one application, with their types (not tracked).</summary>
    Task<List<UserDocument>> ListAttachedAsync(string module, long applicationId);

    Task AttachAsync(ApplicationDocument attachment);

    // ---------- institution review ----------

    /// <summary>
    /// The institution that reviews this student's documents: the university on their main education line, when it is
    /// active and has at least one active reviewer account. Null (always so for non-students): the Commission reviews them.
    /// </summary>
    Task<long?> InstitutionReviewerForAsync(long userId);

    /// <summary>
    /// Re-decides who reviews files still waiting for review, for the students of one institution or for one person.
    /// Run after an institution or its accounts change, or after a person changes their main education line.
    /// Saved at once. Returns how many files were looked at.
    /// </summary>
    Task<int> RerouteWaitingAsync(long? institutionId = null, long? userId = null);

    /// <summary>
    /// Puts the student's verified academic documents back to waiting, because the main education they were checked
    /// against changed. Saved at once.
    /// </summary>
    Task<int> ReopenAcademicAsync(long userId);

    /// <summary>Files waiting for review, per reviewing institution.</summary>
    Task<Dictionary<long, int>> CountWaitingByInstitutionAsync();

    /// <summary>An institution's queue: current files routed to it, with owner and type (not tracked). Waiting ones first.</summary>
    Task<List<UserDocument>> ListForInstitutionAsync(long institutionId, DocumentStatus? status);
}

public interface IUnitOfWork
{
    IInternshipBatchRepository Batches { get; }
    IInternshipApplicationRepository Applications { get; }
    ISetupRepository Setup { get; }
    IUserRepository Users { get; }
    IPermissionRepository Permissions { get; }
    INotificationRepository Notifications { get; }
    IRepository<EmailMessage> Emails { get; }
    IRepository<StudentProfile> StudentProfiles { get; }
    IRepository<Education> Educations { get; }
    IRepository<Holiday> Holidays { get; }
    IRepository<Department> Departments { get; }
    IRepository<DocumentType> DocumentTypes { get; }
    IDocumentRepository Documents { get; }

    IUniversityRepository Universities { get; }
    IRepository<TrainerProfile> TrainerProfiles { get; }

    ISoftSkillSetupRepository SoftSkillSetup { get; }
    ISoftSkillBatchRepository SoftSkillBatches { get; }
    ISoftSkillUniversityGroupRepository SoftSkillUniversityGroups { get; }
    ISoftSkillApplicationRepository SoftSkillApplications { get; }
    ISoftSkillTrainerRepository SoftSkillTrainers { get; }
    ISoftSkillTraineeRepository SoftSkillTrainees { get; }
    ISoftSkillVisitRepository SoftSkillVisits { get; }
    ISoftSkillHonorariumRepository SoftSkillHonoraria { get; }

    IExchangeProposalRepository ExchangeProposals { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Starts a database transaction for work that saves more than once (an institution and its first account).
    /// Disposing it without <see cref="IUnitOfWorkTransaction.CommitAsync"/> rolls everything back.
    /// </summary>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync();
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync();
}
