using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Documents;
using Nexus.Application.Services.Internships;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Internships;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Institutions;

/// <summary>
/// UGC Internship batches of an institution. An assigned student needs no selection test; the institution then places each
/// one in a UGC department with a mentor (cl.12), as in any other batch.
/// </summary>
public sealed class InstitutionInternshipBatches(
    IUnitOfWork uow, ICurrentUserService me, IClock clock, ISetupService setup,
    IRequirementService requirements, ApplicationWorkflow workflow, INotificationService notify)
    : InstitutionProgrammeBatches(uow, me)
{
    private readonly IUnitOfWork uow = uow;

    protected override async Task<string> EligibilityAsync() =>
        $"4th-year undergraduate or postgraduate students, and those who finished a bachelor's or master's in the last {(await setup.GetSnapshotAsync()).Policy.GraduateWindowMonths} months.";

    public override async Task RemoveStudentAsync(long id, long studentId)
    {
        var (institution, batch) = await MineAsync(id);
        var app = (await uow.Applications.ListTrackedForBatchAsync(id, InternshipRules.SeatStatuses)).FirstOrDefault(a => a.StudentId == studentId)
            ?? throw new NotFoundException("Student", studentId);
        if (app.Status != ApplicationStatus.Selected)
            throw new BadRequestException("This student is already placed in a department. Terminate the internship instead.");
        app.RejectionReason = $"Removed from the batch by {institution.Name}.";
        workflow.SetStatus(app, ApplicationStatus.Rejected, app.RejectionReason);
        await notify.NotifyAsync(studentId, "Removed from an internship batch", $"{institution.Name} removed you from {batch.Name}.", Links.Student);
        await uow.SaveChangesAsync();
    }

    protected override async Task<Owned> OwnedAsync(long id)
    {
        var (institution, batch) = await MineAsync(id);
        return new Owned(institution, batch.Status, batch.Capacity, await uow.Batches.TakenSeatsAsync(id));
    }

    protected override async Task<List<Candidate>> CheckAsync(long id, University institution, IReadOnlyCollection<User> users)
    {
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var checklists = await requirements.GetChecklistsAsync(Modules.Internship, users);
        var refs = (await uow.Applications.ListRefsForStudentsAsync(users.Select(u => u.Id).ToList())).ToLookup(a => a.StudentId);
        return users.Select(u =>
        {
            var own = refs[u.Id].ToList();
            // An application already waiting in this batch does not count against the student.
            var pending = own.FirstOrDefault(a => a.BatchId == id && InternshipRules.PendingStatuses.Contains(a.Status));
            var check = InternshipRules.CheckEligibility(AcademicRules.Snapshot(u.StudentProfile, u.MainEducation()),
                own.Where(a => a != pending).Select(a => a.Status), clock.Today, policy);
            // The academic rules are alternatives: meeting one is enough, and failing all is one reason.
            var unmet = check.Rules.Where(x => x.Group is null && !x.Met).ToList();
            if (check.Basis is null) unmet.Insert(0, check.Rules.First(x => x.Group == "academic"));
            return new Candidate(u, own.Any(a => a.BatchId == id && InternshipRules.SeatStatuses.Contains(a.Status)), pending?.Id, check.Basis,
                Problems(u, unmet, x => Problem(x, policy), checklists[u.Id]), checklists[u.Id]);
        }).ToList();
    }

    protected override async Task SeatAsync(long id, University institution, IReadOnlyList<Candidate> students)
    {
        var (_, batch) = await MineAsync(id);
        // Those who applied keep their application; the others get one made for them.
        var seated = new List<(InternshipApplication App, Candidate Student)>();
        foreach (var c in students)
        {
            InternshipApplication app;
            if (c.Pending is { } pendingId)
            {
                app = await uow.Applications.GetDetailAsync(pendingId) ?? throw new NotFoundException("Application", pendingId);
            }
            else
            {
                app = new InternshipApplication
                {
                    BatchId = id, StudentId = c.User.Id, Status = ApplicationStatus.Submitted,
                    AppliedAt = clock.UtcNow, Statement = $"Assigned by {institution.Name}.", Basis = c.Basis,
                };
                await uow.Applications.AddAsync(app);
            }
            workflow.SetStatus(app, ApplicationStatus.Selected, $"Assigned by {institution.Name}");
            seated.Add((app, c));
        }
        await uow.SaveChangesAsync();

        foreach (var (app, c) in seated)
        {
            if (c.Pending is null) await StudentInternshipService.AttachDocumentsAsync(uow, app, c.Checklist);
            await notify.NotifyAsync(app.StudentId, "You are in an internship batch",
                $"{institution.Name} assigned you to {batch.Name}, starting {batch.StartDate:dd MMM yyyy}. You will be placed in a department next.", Links.Student);
        }
        await uow.SaveChangesAsync();
    }

    private async Task<(University Institution, InternshipBatch Batch)> MineAsync(long id)
    {
        var institution = await MyInstitutionAsync();
        var batch = await uow.Batches.GetWithInstitutionAsync(id);
        if (batch is null || batch.InstitutionId != institution.Id) throw new NotFoundException("Batch", id);
        return (institution, batch);
    }

    private static string Problem(EligibilityRule r, InternshipPolicy policy) => r.Id switch
    {
        "academic-a" => $"Must be in 4th year or postgraduate, or have graduated in the last {policy.GraduateWindowMonths} months",
        "identity" => "Identity not verified",
        "not-done" => "Has already had a UGC internship",
        "no-live" => "Has another internship application in progress",
        _ => r.Detail.TrimEnd('.'),
    };
}
