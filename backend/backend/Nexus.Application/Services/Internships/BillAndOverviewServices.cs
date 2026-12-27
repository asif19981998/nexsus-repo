using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Internships;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Users;
using Nexus.Application.Dtos.Users;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Internships;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Internships;

/// <summary>cl.10 allowance: monthly bills across all interns.</summary>
public interface IBillService
{
    /// <param name="status">"all" (billable months, i.e. not Accruing) or one bill status.</param>
    Task<List<BillRowDto>> ListAsync(string? status);

    /// <summary>Step one: the evaluated month's amount is approved. Whoever approves cannot pay it.</summary>
    Task ApproveAsync(long applicationId, string month);

    /// <summary>Takes an approval back before the payment, with a reason; the approver is told.</summary>
    Task SendBackAsync(long applicationId, string month, ReasonRequest request);

    /// <summary>Step two; at the Commission by another account.</summary>
    Task<List<BillRowDto>> PayAsync(long applicationId, string month, PaymentRequest payment, string? listStatus);
}

public sealed class BillService(
    IUnitOfWork uow, ISetupService setup, ICurrentUserService me, IClock clock, INotificationService notify,
    IPayoutService payouts, IInstitutionScope scope) : IBillService
{
    public async Task<List<BillRowDto>> ListAsync(string? status)
    {
        var snap = await setup.GetSnapshotAsync();
        var today = clock.Today;
        var apps = await uow.Applications.ListInternsAsync(InternshipRules.InternStatuses, mentorId: null, await scope.IdAsync());
        var filter = string.IsNullOrWhiteSpace(status) ? "all" : status;
        var payout = await payouts.MaskedForAsync(apps.Select(a => a.StudentId));

        return apps
            .SelectMany(a => InternshipRules.MonthlyBills(a.Internship!, a.Batch.MonthlyAllowance, today, snap)
                .Select(b => new BillRowDto(a.Id, a.Student.FullName, a.Internship!.Department.Name, a.Internship.Mentor?.FullName,
                    b.Month, b.PeriodDays, b.Gross, b.Deduction, b.DeductDays, b.Net, b.Attendance, b.Register, b.Scores, b.Status, b.WithheldReason,
                    b.Score, b.EvaluatedBy, b.PaidAt, b.PaidBy, b.SlipNumber, a.StudentId, payout.GetValueOrDefault(a.StudentId), b.Payment, b.Approval)))
            .Where(b => filter == "all" ? b.Status != BillStatus.Accruing : b.Status == filter)
            .OrderByDescending(b => b.Month)
            .ThenByDescending(b => b.ApplicationId)
            .ToList();
    }

    public async Task ApproveAsync(long applicationId, string month)
    {
        var (app, bill, view) = await LoadAsync(applicationId, month);
        if (view.Status == BillStatus.ReadyToPay) throw new ConflictException("This payment is already approved.");
        PayoutRules.Approve(bill, view.Net!.Value, me.RequireUserId(), me.FullName, clock.UtcNow);
        await notify.NotifyHoldersAsync(Permissions.BillPay, app.Batch.InstitutionId, "Allowance ready to pay",
            $"{app.Student.FullName}'s allowance for {month} (BDT {view.Net:N0}) is approved by {me.FullName} and can be paid.", Links.Intern(app.Id, "allowance", month));
        await uow.SaveChangesAsync();
    }

    public async Task SendBackAsync(long applicationId, string month, ReasonRequest request)
    {
        var reason = PayoutRules.SendBackReason(request.Reason);
        var (app, bill, view) = await LoadAsync(applicationId, month);
        if (view.Status != BillStatus.ReadyToPay) throw new BadRequestException("Only an approved payment can be sent back.");
        if (bill.ApprovedById is { } approver && approver != me.UserId)
            await notify.NotifyAsync(approver, "Payment sent back", $"{app.Student.FullName}'s allowance for {month}: {reason}", Links.Intern(app.Id, "allowance", month));
        PayoutRules.ClearApproval(bill);
        await uow.SaveChangesAsync();
    }

    /// <summary>An evaluated, unpaid month of an intern the caller covers; the last month also waits for the accepted final report (cl.11).</summary>
    private async Task<(InternshipApplication App, AllowanceBill Bill, BillView View)> LoadAsync(long applicationId, string month)
    {
        var app = await uow.Applications.GetDetailAsync(applicationId);
        var bill = app?.Internship?.Bills.FirstOrDefault(b => b.Month == month);
        if (app is null || bill is null || !await scope.CoversAsync(app.Batch.InstitutionId)) throw new BadRequestException("The intern has not submitted this month's report.");
        if (bill.PaidAt is not null) throw new BadRequestException("Already paid.");
        var view = InternshipRules.MonthlyBills(app.Internship!, app.Batch.MonthlyAllowance, clock.Today, await setup.GetSnapshotAsync()).First(b => b.Month == month);
        if (view.Status == BillStatus.AwaitingEvaluation) throw new BadRequestException("The month's report is not evaluated yet.");
        if (view.Status == BillStatus.Withheld) throw new BadRequestException(view.WithheldReason!);
        return (app, bill, view);
    }

    public async Task<List<BillRowDto>> PayAsync(long applicationId, string month, PaymentRequest payment, string? listStatus)
    {
        var (app, bill, view) = await LoadAsync(applicationId, month);
        if (view.Status != BillStatus.ReadyToPay) throw new BadRequestException("This payment is not approved yet.");
        PayoutRules.RequireOtherPayer(bill, me.RequireUserId(), await scope.IdAsync());

        var (account, reference, proof) = await payouts.PrepareAsync(app.StudentId, app.Student.FullName, payment);
        bill.PaidAt = clock.UtcNow;
        bill.PaidById = me.UserId;
        bill.PaidByName = me.FullName;
        bill.MonthlyAllowance = app.Batch.MonthlyAllowance;
        bill.PaidAmount = view.Net!.Value;
        bill.SlipNumber = AllowanceBill.SlipNumberFor(app.Internship!.Id, month);
        PayoutRules.Apply(bill, account, reference, proof);
        await notify.NotifyAsync(app.StudentId, "Allowance paid",
            $"Your allowance for {month} (BDT {view.Net:N0}) is paid to {bill.PaidToMasked}, reference {reference}. Slip {bill.SlipNumber}.", Links.Student);
        try
        {
            await uow.SaveChangesAsync();
        }
        catch
        {
            payouts.Discard(proof);
            throw;
        }
        return await ListAsync(listStatus);
    }
}

public interface IOverviewService
{
    Task<OverviewDto> GetAsync();
}

public sealed class OverviewService(IUnitOfWork uow, ISetupService setup, IClock clock, IInstitutionScope scope, ICurrentUserService me, IPermissionService permissions) : IOverviewService
{
    private static readonly ApplicationStatus[] FunnelOrder =
    [
        ApplicationStatus.Submitted, ApplicationStatus.Shortlisted, ApplicationStatus.Waitlisted, ApplicationStatus.Selected,
        ApplicationStatus.Active, ApplicationStatus.Completed, ApplicationStatus.Certified, ApplicationStatus.NotCertified,
        ApplicationStatus.Rejected, ApplicationStatus.Terminated, ApplicationStatus.Withdrawn,
    ];

    public async Task<OverviewDto> GetAsync()
    {
        var snap = await setup.GetSnapshotAsync();
        var policy = snap.Policy;
        var today = clock.Today;
        var institutionId = await scope.IdAsync();
        var batches = await uow.Batches.ListAsync(institutionId);
        var taken = await uow.Batches.TakenSeatsAsync();
        var apps = await uow.Applications.ListAsync(null, null, institutionId);
        var interns = await uow.Applications.ListInternsAsync(InternshipRules.InternStatuses, mentorId: null, institutionId);

        var active = interns.Where(a => a.Status == ApplicationStatus.Active).ToList();
        var atRisk = active
            .Select(a => (a, sum: InternshipRules.Summary(a.Internship!, today, snap)))
            .Where(x => x.sum.BelowMin)
            .Select(x => new RiskDto(x.a.Student.FullName, x.sum.Pct))
            .ToList();

        var seatsLeft = batches
            .Where(b => b.Status is BatchStatus.ApplicationsOpen or BatchStatus.Selection or BatchStatus.Running)
            .Sum(b => Math.Max(0, b.Capacity - taken.GetValueOrDefault(b.Id)));

        // Only what the caller may act on: an accounts officer is not asked to screen applications.
        var mine = await permissions.GetForUserAsync(me.RequireUserId());
        var actions = new List<OverviewActionDto>();
        void Add(string permission, int n, string label, string tab)
        {
            if (n > 0 && mine.Contains(permission)) actions.Add(new OverviewActionDto(n, label, tab));
        }
        var bills = interns.SelectMany(a => InternshipRules.MonthlyBills(a.Internship!, a.Batch.MonthlyAllowance, today, snap)).ToLookup(b => b.Status);
        Add(Permissions.ApplicationScreen, apps.Count(a => a.Status == ApplicationStatus.Submitted), "applications to screen", "applications");
        Add(Permissions.ApplicationExam, apps.Count(a => a.Status == ApplicationStatus.Shortlisted && a.ExamScore is null), "shortlisted candidates need a test score", "applications");
        Add(Permissions.InternPlace, apps.Count(a => a.Status == ApplicationStatus.Selected), "selected candidates to place in a department", "applications");
        Add(Permissions.AttendanceManage, interns.Count(a => a.Internship!.Attendance.Any(r => r.Status == AttendanceStatus.LeaveRequested)), "interns with leave requests", "interns");
        Add(Permissions.ReportReview, interns.Count(a => a.Internship!.Report?.Status == ReportStatus.Submitted), "final reports to review", "interns");
        Add(Permissions.CertificateIssue, interns.Count(a => a.Status == ApplicationStatus.Completed), "completed internships awaiting evaluation or certificate", "interns");
        Add(Permissions.EvaluationSubmit, interns.Sum(a => a.Internship!.Bills.Count(b => b.EvaluatedAt is null && b.PaidAt is null)), "monthly reports to evaluate", "interns");
        Add(Permissions.BillApprove, bills[BillStatus.AwaitingApproval].Count(), "allowance bills to approve", "stipend");
        Add(Permissions.BillPay, bills[BillStatus.ReadyToPay].Count(), "approved allowance bills to pay", "stipend");

        return new OverviewDto(
            batches.Count(b => b.Status == BatchStatus.ApplicationsOpen),
            apps.Count(a => a.Status is ApplicationStatus.Submitted or ApplicationStatus.Shortlisted or ApplicationStatus.Waitlisted),
            seatsLeft,
            active.Count,
            atRisk,
            actions,
            FunnelOrder.Select(s => new FunnelDto(s.Label(), apps.Count(a => a.Status == s))).ToList());
    }
}
