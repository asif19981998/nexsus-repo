using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.SoftSkills;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Documents;
using Nexus.Application.Services.Institutions;
using Nexus.Application.Services.Internships;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.SoftSkills;

/// <summary>
/// Everything a student does for themself in the Soft Skill programme, on their latest application. With a <c>studentId</c>
/// the caller is an institution account doing it for one of its own students, under the same rules.
/// </summary>
public interface IStudentSoftSkillService
{
    Task<SoftSkillEligibilityDto> GetEligibilityAsync(long? studentId = null);

    /// <summary>Batches open for applications, with the student's university's university group when it takes part.</summary>
    Task<List<OpenBatchDto>> ListOpenBatchesAsync(long? studentId = null);

    Task<MySoftSkillDto?> GetMineAsync(long? studentId = null);
    Task<MySoftSkillDto> ApplyAsync(SoftSkillApplyRequest request, long? studentId = null);
    Task<MySoftSkillDto> WithdrawAsync(long? studentId = null);
    Task<MySoftSkillDto> RequestLeaveAsync(SoftSkillLeaveRequest request, long? studentId = null);
    Task<MySoftSkillDto> SubmitReportAsync(LearningReportRequest request, long? studentId = null);
}

public sealed class StudentSoftSkillService(
    IUnitOfWork uow, ISoftSkillSetupService setup, ICurrentUserService me, IStudentActorResolver actors, IClock clock, 
    INotificationService notify, SoftSkillWorkflow workflow, IRequirementService requirements) : IStudentSoftSkillService
{
    public async Task<SoftSkillEligibilityDto> GetEligibilityAsync(long? studentId = null)
    {
        var userId = (await actors.ForAsync(studentId)).Id;
        var (academic, university) = await AcademicAsync(userId);
        var statuses = await uow.SoftSkillApplications.GetStatusesForStudentAsync(userId);
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var r = SoftSkillRules.CheckEligibility(academic, statuses, policy);
        var docs = DocumentsRule(await requirements.GetChecklistAsync(Modules.SoftSkill, userId));
        return new SoftSkillEligibilityDto(r.Eligible && docs.Met, r.Basis, [.. r.Rules, docs], university);
    }

    public async Task<List<OpenBatchDto>> ListOpenBatchesAsync(long? studentId = null)
    {
        var userId = (await actors.ForAsync(studentId)).Id;
        var (academic, _) = await AcademicAsync(userId);
        var today = clock.Today;
        var batches = await uow.SoftSkillBatches.ListAsync();
        var taken = await uow.SoftSkillBatches.TakenSeatsByUniversityGroupAsync();
        return batches
            .Where(b => b.Status == BatchStatus.ApplicationsOpen && today <= b.ApplyTo)
            // An institution's own batch is only for its own students.
            .Where(b => b.InstitutionId is null || b.InstitutionId == academic?.UniversityId)
            .Select(b =>
            {
                var c = academic?.UniversityId is { } uid ? b.UniversityGroups.FirstOrDefault(x => x.UniversityId == uid) : null;
                return new OpenBatchDto(b.Id, b.Code, b.Name, b.ApplyFrom, b.ApplyTo, b.StartDate, b.EndDate, b.MonthlyStipend,
                    c?.Id, c?.University.Name, c is null ? null : Math.Max(0, c.Capacity - taken.GetValueOrDefault(c.Id)), c?.Capacity, c?.Venue);
            })
            .ToList();
    }

    public async Task<MySoftSkillDto?> GetMineAsync(long? studentId = null)
    {
        var app = await uow.SoftSkillApplications.GetLatestForStudentAsync((await actors.ForAsync(studentId)).Id);
        return app is null ? null : await DetailAsync(app);
    }

    public async Task<MySoftSkillDto> ApplyAsync(SoftSkillApplyRequest r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var userId = student.Id;
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var batch = await uow.SoftSkillBatches.GetWithUniversityGroupsAsync(r.BatchId) ?? throw new NotFoundException("Batch", r.BatchId);
        var today = clock.Today;
        if (batch.Status != BatchStatus.ApplicationsOpen) throw new BadRequestException("This batch is not accepting applications.");
        if (today < batch.ApplyFrom || today > batch.ApplyTo)
            throw new BadRequestException($"The application window is {batch.ApplyFrom:dd MMM yyyy} to {batch.ApplyTo:dd MMM yyyy}.");

        var (academic, _) = await AcademicAsync(userId);
        var statuses = await uow.SoftSkillApplications.GetStatusesForStudentAsync(userId);
        var elig = SoftSkillRules.CheckEligibility(academic, statuses, policy);
        if (!elig.Eligible)
        {
            var failed = elig.Rules.First(x => !x.Met);
            throw new BadRequestException($"Not eligible: {failed.Label}.");
        }

        // cl.6 (ক): seats are per university, so the student applies at their own university's university group.
        var universityGroup = batch.UniversityGroups.FirstOrDefault(c => c.UniversityId == academic!.UniversityId)
            ?? throw new BadRequestException($"{academic!.University} does not take part in this batch.");

        var checklist = await requirements.GetChecklistAsync(Modules.SoftSkill, userId);
        if (!checklist.Ready) throw new BadRequestException($"These documents must be uploaded and verified first: {string.Join(", ", checklist.Missing)}.");

        var statement = r.Statement?.Trim() ?? "";
        if (statement.Length < policy.MinStatementLength)
            throw new BadRequestException($"Write at least {policy.MinStatementLength} characters on why you want to join.");
        if (statement.Length > SoftSkillApplication.MaxStatementLength)
            throw new BadRequestException($"The statement can have at most {SoftSkillApplication.MaxStatementLength} characters.");

        var app = new SoftSkillApplication
        {
            BatchId = batch.Id,
            UniversityGroupId = universityGroup.Id,
            StudentId = userId,
            Status = ApplicationStatus.Submitted,
            AppliedAt = clock.UtcNow,
            Statement = statement,
            Basis = elig.Basis,
        };
        app.History.Add(new SoftSkillApplicationHistory { Status = ApplicationStatus.Submitted, At = clock.UtcNow, ById = me.UserId, ByName = me.FullName, Note = student.Note("Application submitted") });
        await uow.SoftSkillApplications.AddAsync(app);
        await uow.SaveChangesAsync();

        // The library's versions now go with the application; later uploads do not change what was sent.
        await AttachDocumentsAsync(uow, app, checklist);

        await notify.NotifyHoldersAsync(Permissions.SoftSkill.ApplicationScreen, batch.InstitutionId, "New Soft Skill application",
            student.Note($"{student.Name} ({universityGroup.University.Name}) applied to {batch.Name}") + ".", Links.SoftSkillApplication(app.Id));
        await notify.NotifyAsync(userId, "Application received", student.Note($"Your application to {batch.Name} is submitted") + ".", Links.SoftSkillStudent);
        await uow.SaveChangesAsync();
        return await DetailAsync(await LatestAsync(student));
    }

    public async Task<MySoftSkillDto> WithdrawAsync(long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var app = await LatestAsync(student);
        if (!SoftSkillRules.WithdrawableStatuses.Contains(app.Status)) throw new BadRequestException("This application can no longer be withdrawn.");
        workflow.SetStatus(app, ApplicationStatus.Withdrawn, StudentInternshipService.WithdrawnNote(student));
        await actors.TellStudentAsync(student, $"withdrew your application to {app.Batch.Name}.", Links.SoftSkillStudent);
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    public async Task<MySoftSkillDto> RequestLeaveAsync(SoftSkillLeaveRequest r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var (app, trainee) = await ActiveTraineeAsync(student);
        var session = trainee.UniversityGroup.Sessions.FirstOrDefault(s => s.Id == r.SessionId) ?? throw new BadRequestException("Choose one of the university group's sessions.");
        if (session.Status != SessionStatus.Scheduled) throw new BadRequestException("Leave can be asked only for a session that has not been held.");
        if (session.Date < clock.Today) throw new BadRequestException("That session is in the past.");
        if (!Enum.TryParse<LeaveReasonType>(r.ReasonType, true, out var type) || !Enum.IsDefined(type))
            throw new BadRequestException("Choose the reason: health or another acceptable reason (cl.11 ছ).");
        var reason = r.Reason?.Trim() ?? "";
        if (reason.Length < 5) throw new BadRequestException("Explain the reason (cl.11 ছ).");
        if (reason.Length > SoftSkillAttendance.MaxReasonLength) throw new BadRequestException($"The reason can have at most {SoftSkillAttendance.MaxReasonLength} characters.");
        if (trainee.Attendance.Any(a => a.SessionId == session.Id)) throw new BadRequestException("There is already a record for that session.");

        trainee.Attendance.Add(new SoftSkillAttendance { SessionId = session.Id, Status = AttendanceStatus.LeaveRequested, ReasonType = type, Reason = reason });
        await actors.TellStudentAsync(student, $"asked for leave for you on {session.Date:dd MMM yyyy}.", Links.SoftSkillStudent);
        if (trainee.UniversityGroup.CoordinatorId is { } coordinator)
            await notify.NotifyAsync(coordinator, "Soft Skill leave request", student.Note($"{student.Name} asked for leave on {session.Date:dd MMM yyyy}") + ".", Links.SoftSkillUniversityGroup(trainee.UniversityGroupId, "leave"));
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    public async Task<MySoftSkillDto> SubmitReportAsync(LearningReportRequest r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var app = await LatestAsync(student);
        if (app.Trainee is null || app.Status is not (ApplicationStatus.Active or ApplicationStatus.Completed))
            throw new BadRequestException("Only a trainee in training can submit the learning report.");
        var trainee = await uow.SoftSkillTrainees.GetDetailAsync(app.Trainee.Id) ?? throw new NotFoundException("Trainee", app.Trainee.Id);
        var policy = (await setup.GetSnapshotAsync()).Policy;
        if (!Enum.TryParse<LearningReportType>(r.Type, true, out var type) || !Enum.IsDefined(type))
            throw new BadRequestException("Choose a learning report or a small project (cl.11 ঝ).");
        var title = r.Title?.Trim() ?? "";
        if (title.Length < 3 || title.Length > SoftSkillLearningReport.MaxTitleLength)
            throw new BadRequestException($"Give a title of 3–{SoftSkillLearningReport.MaxTitleLength} characters.");
        var text = r.Text?.Trim() ?? "";
        if (text.Length < policy.MinReportLength) throw new BadRequestException($"Write at least {policy.MinReportLength} characters.");
        if (text.Length > SoftSkillLearningReport.MaxTextLength) throw new BadRequestException($"At most {SoftSkillLearningReport.MaxTextLength} characters.");
        if (trainee.Report?.Status == ReportStatus.Accepted) throw new BadRequestException("The report is already accepted.");

        if (trainee.Report is null)
        {
            trainee.Report = new SoftSkillLearningReport { Type = type, Title = title, Text = text, SubmittedAt = clock.UtcNow };
        }
        else
        {
            trainee.Report.Type = type;
            trainee.Report.Title = title;
            trainee.Report.Text = text;
            trainee.Report.SubmittedAt = clock.UtcNow;
            trainee.Report.Status = ReportStatus.Submitted;
        }
        await actors.TellStudentAsync(student, $"submitted your {(type == LearningReportType.MiniProject ? "small project" : "learning report")}.", Links.SoftSkillStudent);
        if (trainee.UniversityGroup.CoordinatorId is { } coordinator)
            await notify.NotifyAsync(coordinator, "Learning report submitted", student.Note($"{student.Name}'s {(type == LearningReportType.MiniProject ? "small project" : "learning report")} is submitted") + ". It awaits review.", Links.SoftSkillUniversityGroup(trainee.UniversityGroupId, "trainees"));
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    // ---------- helpers ----------

    /// <summary>Attaches the checklist's documents to a saved application.</summary>
    internal static async Task AttachDocumentsAsync(IUnitOfWork uow, SoftSkillApplication app, ModuleChecklistDto checklist)
    {
        var attached = checklist.Rows.Where(x => x.Document is not null).Select(x => x.Document!).ToList();
        foreach (var d in attached)
            await uow.Documents.AttachAsync(new ApplicationDocument { Module = Modules.SoftSkill, ApplicationId = app.Id, UserDocumentId = d.Id });
        var codes = string.Join(",", attached.Select(d => d.TypeCode));
        app.Documents = codes.Length <= 200 ? codes : codes[..200];
    }

    /// <summary>The checklist as one eligibility row, so the programme page shows it with the cl.7 conditions.</summary>
    private static EligibilityRule DocumentsRule(ModuleChecklistDto c) =>
        new("documents", "Nexus rule", "Required documents verified", c.Ready,
            c.Ready ? "Every required document is uploaded and verified." : $"Missing: {string.Join(", ", c.Missing)}.", null);

    private async Task<(SoftSkillAcademic? Academic, UniversityDto? University)> AcademicAsync(long userId)
    {
        var (profile, main) = await uow.Users.GetAcademicAsync(userId);
        if (profile is null && main is null) return (null, null);
        var u = main?.University;
        var academic = new SoftSkillAcademic(main?.Level, main?.Status, main?.CurrentYear, main?.Programme,
            u?.Id, u?.Name ?? main?.Institution, u is { IsPublic: true, IsActive: true }, profile?.IdentityVerified == true);
        return (academic, u is null ? null : SoftSkillMapper.University(u));
    }

    private async Task<SoftSkillApplication> LatestAsync(StudentActor student) =>
        await uow.SoftSkillApplications.GetLatestForStudentAsync(student.Id) ?? throw new NotFoundException("There is no Soft Skill application.");

    private async Task<(SoftSkillApplication App, SoftSkillTrainee Trainee)> ActiveTraineeAsync(StudentActor student)
    {
        var app = await LatestAsync(student);
        if (app.Trainee is null || app.Status != ApplicationStatus.Active) throw new BadRequestException("The student is not in a running training.");
        var trainee = await uow.SoftSkillTrainees.GetDetailAsync(app.Trainee.Id) ?? throw new NotFoundException("Trainee", app.Trainee.Id);
        return (app, trainee);
    }

    private async Task<MySoftSkillDto> DetailAsync(SoftSkillApplication app)
    {
        var attached = await SoftSkillMapper.AttachedAsync(uow, Modules.SoftSkill, app.Id);
        TraineeDto? trainee = null;
        if (app.Trainee is not null)
        {
            var t = await uow.SoftSkillTrainees.GetDetailAsync(app.Trainee.Id);
            if (t is not null) trainee = SoftSkillMapper.Trainee(t, await setup.GetSnapshotAsync(), clock.Today);
        }
        return new MySoftSkillDto(SoftSkillMapper.Application(app, attached), trainee);
    }
}
