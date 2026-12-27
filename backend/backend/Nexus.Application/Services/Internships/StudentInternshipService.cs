using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Internships;
using Nexus.Application.Services.Documents;
using Nexus.Domain.Entities.Documents;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Institutions;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Internships;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Internships;

/// <summary>
/// Everything a student does for themself, on their latest application. With a <c>studentId</c> the caller is an institution
/// account doing it for one of its own students, under the same rules.
/// </summary>
public interface IStudentInternshipService
{
    Task<EligibilityDto> GetEligibilityAsync(long? studentId = null);

    /// <summary>Batches that take applications now: the Commission's, and those of the student's own institution.</summary>
    Task<List<BatchDto>> ListOpenBatchesAsync(long? studentId = null);
    Task<ApplicationDetailDto?> GetMyApplicationAsync(long? studentId = null);
    Task<ApplicationDetailDto> ApplyAsync(ApplyRequest request, long? studentId = null);
    Task<ApplicationDetailDto> WithdrawAsync(long? studentId = null);
    Task<ApplicationDetailDto> RequestLeaveAsync(LeaveRequestBody request, long? studentId = null);
    Task<ApplicationDetailDto> SubmitBillAsync(string month, SubmitMonthlyReportRequest request, long? studentId = null);
    Task<ApplicationDetailDto> SubmitReportAsync(SubmitReportRequest request, long? studentId = null);
}

public sealed class StudentInternshipService(
    IUnitOfWork uow, ISetupService setup, ICurrentUserService me, IStudentActorResolver actors, IClock clock,
    INotificationService notify, ApplicationWorkflow workflow, IRequirementService requirements) : IStudentInternshipService
{
    public async Task<EligibilityDto> GetEligibilityAsync(long? studentId = null)
    {
        var userId = (await actors.ForAsync(studentId)).Id;
        var (studentProfile, main) = await uow.Users.GetAcademicAsync(userId);
        var profile = AcademicRules.Snapshot(studentProfile, main);
        var statuses = await uow.Applications.GetStatusesForStudentAsync(userId);
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var r = InternshipRules.CheckEligibility(profile, statuses, clock.Today, policy);
        var checklist = await requirements.GetChecklistAsync(Modules.Internship, userId);
        var docs = DocumentsRule(checklist);
        return new EligibilityDto(r.Eligible && docs.Met, r.Basis, [.. r.Rules, docs]);
    }

    public async Task<List<BatchDto>> ListOpenBatchesAsync(long? studentId = null)
    {
        var (_, main) = await uow.Users.GetAcademicAsync((await actors.ForAsync(studentId)).Id);
        var taken = await uow.Batches.TakenSeatsAsync();
        return (await uow.Batches.ListAsync())
            .Where(b => b.Status == BatchStatus.ApplicationsOpen && (b.InstitutionId is null || b.InstitutionId == main?.UniversityId))
            .Select(b => BatchService.ToDto(b, taken.GetValueOrDefault(b.Id)))
            .ToList();
    }

    /// <summary>The checklist as one eligibility row, so the programme page shows it with the cl.7 conditions.</summary>
    private static EligibilityRule DocumentsRule(ModuleChecklistDto c) =>
        new("documents", "Nexus rule", "Required documents verified", c.Ready,
            c.Ready ? "Every required document is uploaded and verified." : $"Missing: {string.Join(", ", c.Missing)}.", null);

    public async Task<ApplicationDetailDto?> GetMyApplicationAsync(long? studentId = null)
    {
        var app = await uow.Applications.GetLatestForStudentAsync((await actors.ForAsync(studentId)).Id);
        return app is null ? null : await DetailAsync(app);
    }

    public async Task<ApplicationDetailDto> ApplyAsync(ApplyRequest r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var userId = student.Id;
        var snap = await setup.GetSnapshotAsync();
        var policy = snap.Policy;
        var batch = await uow.Batches.GetByIdAsync(r.BatchId) ?? throw new NotFoundException("Batch", r.BatchId);
        var today = clock.Today;

        if (batch.Status != BatchStatus.ApplicationsOpen) throw new BadRequestException("This batch is not accepting applications.");
        if (today < batch.ApplyFrom || today > batch.ApplyTo)
            throw new BadRequestException($"The application window is {batch.ApplyFrom:dd MMM yyyy} to {batch.ApplyTo:dd MMM yyyy}.");

        var (studentProfile, main) = await uow.Users.GetAcademicAsync(userId);
        if (batch.InstitutionId is not null && batch.InstitutionId != main?.UniversityId)
            throw new BadRequestException("This batch is only for students of the institution that opened it.");
        var profile = AcademicRules.Snapshot(studentProfile, main);
        var statuses = await uow.Applications.GetStatusesForStudentAsync(userId);
        var elig = InternshipRules.CheckEligibility(profile, statuses, today, policy);
        if (!elig.Eligible)
        {
            var failed = elig.Rules.FirstOrDefault(x => x.Group is null && !x.Met);
            throw new BadRequestException(failed is null ? "Not eligible under the policy (cl.7)." : $"Not eligible: {failed.Label}.");
        }

        // The student's institution verifies the documents before the student can apply.
        var checklist = await requirements.GetChecklistAsync(Modules.Internship, userId);
        if (!checklist.Ready) throw new BadRequestException($"These documents must be uploaded and verified first: {string.Join(", ", checklist.Missing)}.");

        var statement = r.Statement?.Trim() ?? "";
        if (statement.Length < policy.MinStatementLength)
            throw new BadRequestException($"Write at least {policy.MinStatementLength} characters in the statement of purpose.");

        var departments = await uow.Setup.GetDepartmentsAsync(activeOnly: true);
        var prefs = r.PreferredDepartmentIds.Distinct().Where(id => departments.Any(d => d.Id == id)).Take(policy.MaxPreferredDepartments).ToList();
        if (prefs.Count == 0) throw new BadRequestException("Choose at least one preferred department.");

        var app = new InternshipApplication
        {
            BatchId = batch.Id,
            StudentId = userId,
            Status = ApplicationStatus.Submitted,
            AppliedAt = clock.UtcNow,
            Statement = statement,
            Basis = elig.Basis,
            PreferredDepartments = prefs.Select((id, i) => new ApplicationPreferredDepartment { DepartmentId = id, Rank = i + 1 }).ToList(),
        };
        app.History.Add(new ApplicationStatusHistory { Status = ApplicationStatus.Submitted, At = clock.UtcNow, ById = me.UserId, ByName = me.FullName, Note = student.Note("Application submitted") });

        await uow.Applications.AddAsync(app);
        await uow.SaveChangesAsync();

        // The versions in the library now go with the application; later uploads do not change what was sent.
        await AttachDocumentsAsync(uow, app, checklist);

        await notify.NotifyHoldersAsync(Permissions.ApplicationScreen, batch.InstitutionId, "New UGC internship application", student.Note($"{student.Name} applied to {batch.Name}") + ".", Links.InternshipApplication(app.Id));
        await notify.NotifyAsync(userId, "Application received", student.Note($"Your application to {batch.Name} is submitted") + ".", Links.Student);
        await uow.SaveChangesAsync();

        return await DetailAsync(await LatestAsync(student));
    }

    public async Task<ApplicationDetailDto> WithdrawAsync(long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var app = await LatestAsync(student);
        if (!InternshipRules.WithdrawableStatuses.Contains(app.Status)) throw new BadRequestException("This application can no longer be withdrawn.");
        workflow.SetStatus(app, ApplicationStatus.Withdrawn, WithdrawnNote(student));
        await actors.TellStudentAsync(student, $"withdrew your application to {app.Batch.Name}.", Links.Student);
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    // Signing in and out is done in the mobile app only (selfie and location): see AttendanceService.PunchAsync.

    public async Task<ApplicationDetailDto> RequestLeaveAsync(LeaveRequestBody r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var (app, it) = await ActiveInternshipAsync(student);
        if (r.Date is not { } date) throw new BadRequestException("Choose a date.");
        if (!InternshipRules.IsWorkingDay(date, (await setup.GetSnapshotAsync()).Calendar)) throw new BadRequestException("That date is a weekend or a holiday.");
        if (date < it.StartDate || date > it.EndDate) throw new BadRequestException("The date is outside the internship period.");
        var reason = r.Reason?.Trim() ?? "";
        if (reason.Length < 5) throw new BadRequestException("Give a valid reason (cl.11 ঞ).");
        if (it.Attendance.Any(a => a.Date == date)) throw new BadRequestException("There is already a record for that date.");

        it.Attendance.Add(new AttendanceRecord { Date = date, Status = AttendanceStatus.LeaveRequested, Reason = reason });
        await TellStaffAsync(app, "Intern leave request", student.Note($"{student.Name} asked for leave on {date:dd MMM yyyy}") + ".", Links.Intern(app.Id, "attendance"));
        await actors.TellStudentAsync(student, $"asked for leave for you on {date:dd MMM yyyy}.", Links.Student);
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    public async Task<ApplicationDetailDto> SubmitBillAsync(string month, SubmitMonthlyReportRequest r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var app = await LatestAsync(student);
        var it = app.Internship ?? throw new BadRequestException("No internship yet.");
        var bill = InternshipRules.MonthlyBills(it, app.Batch.MonthlyAllowance, clock.Today, await setup.GetSnapshotAsync()).FirstOrDefault(b => b.Month == month)
            ?? throw new BadRequestException("That month has not started yet or is outside the internship.");
        if (bill.Status != BillStatus.ReportDue)
            throw new BadRequestException(bill.Status == BillStatus.Accruing
                ? "The month is not over yet; submit its report after the last day."
                : "This month's report is already submitted.");
        var report = r.Report?.Trim() ?? "";
        if (report.Length < AllowanceBill.MinReportLength)
            throw new BadRequestException($"Write at least {AllowanceBill.MinReportLength} characters on the month's work.");
        if (report.Length > AllowanceBill.MaxReportLength)
            throw new BadRequestException($"The report can have at most {AllowanceBill.MaxReportLength} characters.");

        it.Bills.Add(new AllowanceBill { Month = month, Report = report, SubmittedAt = clock.UtcNow });
        await TellStaffAsync(app, "Monthly report submitted",
            student.Note($"{student.Name}'s report for {month} is submitted") + ". It awaits evaluation.", Links.Intern(app.Id, "allowance", month));
        await actors.TellStudentAsync(student, $"submitted your monthly report for {month}.", Links.Student);
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    public async Task<ApplicationDetailDto> SubmitReportAsync(SubmitReportRequest r, long? studentId = null)
    {
        var student = await actors.ForAsync(studentId);
        var app = await LatestAsync(student);
        if (app.Internship is not { } it || app.Status is not (ApplicationStatus.Active or ApplicationStatus.Completed))
            throw new BadRequestException("No internship to report on.");
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var text = r.Text?.Trim() ?? "";
        if (text.Length < policy.MinReportLength) throw new BadRequestException($"The report needs at least {policy.MinReportLength} characters.");
        if (it.Report?.Status == ReportStatus.Accepted) throw new BadRequestException("The report is already accepted.");

        if (it.Report is null)
        {
            it.Report = new InternshipReport { Text = text, SubmittedAt = clock.UtcNow, Status = ReportStatus.Submitted };
        }
        else
        {
            it.Report.Text = text;
            it.Report.SubmittedAt = clock.UtcNow;
            it.Report.Status = ReportStatus.Submitted;
        }
        await TellStaffAsync(app, "Final report submitted", student.Note($"{student.Name}'s final report is submitted") + ". It awaits review.", Links.Intern(app.Id, "report"));
        await actors.TellStudentAsync(student, "submitted your final report.", Links.Student);
        await uow.SaveChangesAsync();
        return await DetailAsync(app);
    }

    // ---------- helpers ----------

    /// <summary>
    /// Tells the intern's mentor and the staff who run internships. Not everyone who may view interns: an accounts officer
    /// does, to pay them, but has nothing to do here.
    /// </summary>
    private Task TellStaffAsync(InternshipApplication app, string title, string body, string link) =>
        notify.NotifyHoldersAsync(Permissions.InternComplete, app.Batch.InstitutionId, title, body, link, app.Internship?.MentorId);

    /// <summary>Attaches the checklist's current documents to a saved application and returns how many there are.</summary>
    internal static async Task<int> AttachDocumentsAsync(IUnitOfWork uow, InternshipApplication app, ModuleChecklistDto checklist)
    {
        var attached = checklist.Rows.Where(r => r.Document is not null).Select(r => r.Document!).ToList();
        foreach (var d in attached)
            await uow.Documents.AttachAsync(new ApplicationDocument { Module = Modules.Internship, ApplicationId = app.Id, UserDocumentId = d.Id });
        var codes = string.Join(",", attached.Select(d => d.TypeCode));
        app.Documents = codes.Length <= 200 ? codes : codes[..200];
        return attached.Count;
    }

    internal static string WithdrawnNote(StudentActor student) => student.Institution is null ? "Withdrawn by applicant" : student.Note("Withdrawn");

    private async Task<InternshipApplication> LatestAsync(StudentActor student) =>
        await uow.Applications.GetLatestForStudentAsync(student.Id) ?? throw new NotFoundException("There is no UGC internship application.");

    private async Task<(InternshipApplication, Domain.Entities.Internships.Internship)> ActiveInternshipAsync(StudentActor student)
    {
        var app = await LatestAsync(student);
        if (app.Status != ApplicationStatus.Active || app.Internship is null) throw new BadRequestException("No active internship.");
        return (app, app.Internship);
    }

    private async Task<ApplicationDetailDto> DetailAsync(InternshipApplication app) =>
        InternshipMapper.Detail(app, await setup.GetSnapshotAsync(), clock.Today, await InternshipMapper.AttachedAsync(uow, app.Id));
}
