using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Data;

public interface IUniversityRepository : IRepository<University>
{
    /// <summary>
    /// By sort order, then name. <paramref name="registeredOnly"/>: only institutions created on the Institutions page,
    /// that is, with at least one active Institution account. Those are the only ones people can pick.
    /// </summary>
    Task<List<University>> ListAsync(bool activeOnly, bool registeredOnly = false);

    /// <summary>Active, with at least one active Institution account.</summary>
    Task<bool> IsRegisteredAsync(long id);
}

public interface ISoftSkillSetupRepository
{
    Task<SoftSkillPolicy> GetPolicyAsync();

    /// <summary>Active topics in cl.13 order.</summary>
    Task<List<SoftSkillTopic>> GetTopicsAsync();

    /// <summary>Highest band first.</summary>
    Task<List<SoftSkillGradeBand>> GetGradeBandsAsync();
}

/// <summary>An application without its details, to check many students at once.</summary>
public sealed record ApplicationRef(long Id, long StudentId, long BatchId, string BatchName, ApplicationStatus Status);

public interface ISoftSkillBatchRepository : IRepository<SoftSkillBatch>
{
    /// <summary>Every batch with its university groups, universities and coordinators, newest first (not tracked).</summary>
    Task<List<SoftSkillBatch>> ListAsync(long? institutionId = null);

    /// <summary>One batch with its university groups, tracked for updates.</summary>
    Task<SoftSkillBatch?> GetWithUniversityGroupsAsync(long id);

    /// <summary>Seats taken per university group id (Selected and later, not withdrawn, rejected or cancelled).</summary>
    Task<Dictionary<long, int>> TakenSeatsByUniversityGroupAsync();
    Task<int> TakenSeatsAsync(long universityGroupId);

    /// <summary>
    /// Batches in a year, cancelled ones too: the Commission's national ones, or one institution's own when
    /// <paramref name="institutionId"/> is given. Used to number the next one.
    /// </summary>
    Task<int> CountInYearAsync(int year, long? institutionId = null);

    /// <summary>Sessions and monitoring visits of the batch (not cancelled) dated outside <paramref name="from"/>–<paramref name="to"/>.</summary>
    Task<int> CountDatedWorkOutsideAsync(long batchId, DateOnly from, DateOnly to);
}

public interface ISoftSkillApplicationRepository : IRepository<SoftSkillApplication>
{
    /// <summary>One application with batch, university group, student, history and trainee, tracked.</summary>
    Task<SoftSkillApplication?> GetDetailAsync(long id);

    /// <summary>The student's most recent application, tracked.</summary>
    Task<SoftSkillApplication?> GetLatestForStudentAsync(long studentId);

    Task<List<ApplicationStatus>> GetStatusesForStudentAsync(long studentId);

    /// <summary>Every application of these students, in any batch.</summary>
    Task<List<ApplicationRef>> ListRefsForStudentsAsync(IReadOnlyCollection<long> studentIds);

    /// <summary>For the admin list (not tracked).</summary>
    Task<List<SoftSkillApplication>> ListAsync(long? batchId, long? universityGroupId, ApplicationStatus? status, long? institutionId = null);

    /// <summary>A batch's applications in the given statuses, with history, tracked: used when the batch changes status.</summary>
    Task<List<SoftSkillApplication>> ListTrackedForBatchAsync(long batchId, IReadOnlyCollection<ApplicationStatus> statuses);
}

public interface ISoftSkillUniversityGroupRepository : IRepository<SoftSkillUniversityGroup>
{
    /// <summary>
    /// A university group with everything its screens need: batch, university, coordinator, sessions (topic, trainer, attendance),
    /// assessments with results, and trainees (student, report, stipends). Tracked.
    /// </summary>
    Task<SoftSkillUniversityGroup?> GetDetailAsync(long id);

    /// <summary>University groups with batch, university and coordinator. <paramref name="userId"/>: only those the person coordinates or trains.</summary>
    Task<List<SoftSkillUniversityGroup>> ListAsync(long? batchId, long? userId, long? institutionId = null);
}

public interface ISoftSkillTrainerRepository : IRepository<SoftSkillTrainer>
{
    /// <summary>The person's trainer registration with its university, tracked.</summary>
    Task<SoftSkillTrainer?> GetForUserAsync(long userId);

    /// <summary>With user and university (not tracked).</summary>
    Task<List<SoftSkillTrainer>> ListAsync(TrainerStatus? status, long? universityId);
}

public interface ISoftSkillTraineeRepository : IRepository<SoftSkillTrainee>
{
    /// <summary>A trainee with application (student, batch, history), university group (batch, university, sessions, assessments) and own records. Tracked.</summary>
    Task<SoftSkillTrainee?> GetDetailAsync(long id);

    /// <summary>The same graph for many trainees (not tracked).</summary>
    Task<List<SoftSkillTrainee>> ListAsync(long? batchId, long? universityGroupId, long? institutionId = null);
}

/// <summary>cl.14 (ঘ) monitoring visits.</summary>
public interface ISoftSkillVisitRepository : IRepository<SoftSkillMonitoringVisit>
{
    /// <summary>With university group (batch, university), monitor and session topic; not tracked. Null filters match all.</summary>
    Task<List<SoftSkillMonitoringVisit>> ListAsync(long? batchId, long? universityGroupId, long? monitorId, VisitStatus? status, long? institutionId = null);

    /// <summary>One visit with the same graph, tracked.</summary>
    Task<SoftSkillMonitoringVisit?> GetDetailAsync(long id);
}

/// <summary>cl.17 honoraria: the paid rows and the sources that make an honorarium due.</summary>
public interface ISoftSkillHonorariumRepository : IRepository<SoftSkillHonorarium>
{
    /// <summary>Paid rows, filtered to one person or one batch when given (not tracked).</summary>
    Task<List<SoftSkillHonorarium>> ListRecordedAsync(long? batchId, long? personId, long? institutionId = null);

    /// <summary>Held sessions with university group (batch, university), trainer and topic (not tracked).</summary>
    Task<List<SoftSkillSession>> ListHeldSessionsAsync(long? batchId, long? trainerId, long? institutionId = null);

    /// <summary>University groups whose final report is sent and that have a coordinator, with batch, university, coordinator (not tracked).</summary>
    Task<List<SoftSkillUniversityGroup>> ListReportedUniversityGroupsAsync(long? batchId, long? coordinatorId, long? institutionId = null);

    /// <summary>Submitted visits with university group (batch, university) and monitor (not tracked).</summary>
    Task<List<SoftSkillMonitoringVisit>> ListSubmittedVisitsAsync(long? batchId, long? monitorId, long? institutionId = null);

    Task<bool> IsPaidAsync(HonorariumKind kind, long sourceId);
}
