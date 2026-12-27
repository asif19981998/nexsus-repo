using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.SoftSkills;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Documents;
using Nexus.Application.Services.SoftSkills;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Institutions;

/// <summary>
/// Soft Skill Training batches of an institution. The training itself (sessions, attendance, marks, certificates) runs as
/// in any other batch.
/// </summary>
public sealed class InstitutionSoftSkillBatches(
    IUnitOfWork uow, ICurrentUserService me, IClock clock, ISoftSkillSetupService setup,
    IRequirementService requirements, SoftSkillWorkflow workflow, INotificationService notify)
    : InstitutionProgrammeBatches(uow, me)
{
    private readonly IUnitOfWork uow = uow;

    protected override async Task<string> EligibilityAsync()
    {
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var years = policy.MinStudyYear == policy.MaxStudyYear ? $"year {policy.MinStudyYear}" : $"year {policy.MinStudyYear}–{policy.MaxStudyYear}";
        return $"Undergraduate students in {years} of a public university.";
    }

    public override async Task RemoveStudentAsync(long id, long studentId)
    {
        var (institution, batch, _) = await MineAsync(id);
        var app = (await uow.SoftSkillApplications.ListTrackedForBatchAsync(id, SoftSkillRules.TraineeStatuses)).FirstOrDefault(a => a.StudentId == studentId)
            ?? throw new NotFoundException("Student", studentId);
        if (app.Status != ApplicationStatus.Selected)
            throw new BadRequestException("The training has started. Cancel the trainee's participation instead (cl.11 ঞ).");
        app.RejectionReason = $"Removed from the batch by {institution.Name}.";
        workflow.SetStatus(app, ApplicationStatus.Rejected, app.RejectionReason);
        await notify.NotifyAsync(studentId, "Removed from a Soft Skill batch", $"{institution.Name} removed you from {batch.Name}.", Links.SoftSkillStudent);
        await uow.SaveChangesAsync();
    }

    protected override async Task<Owned> OwnedAsync(long id)
    {
        var (institution, batch, group) = await MineAsync(id);
        return new Owned(institution, batch.Status, group.Capacity, await uow.SoftSkillBatches.TakenSeatsAsync(group.Id));
    }

    protected override async Task<List<Candidate>> CheckAsync(long id, University institution, IReadOnlyCollection<User> users)
    {
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var checklists = await requirements.GetChecklistsAsync(Modules.SoftSkill, users);
        var refs = (await uow.SoftSkillApplications.ListRefsForStudentsAsync(users.Select(u => u.Id).ToList())).ToLookup(a => a.StudentId);
        return users.Select(u =>
        {
            var own = refs[u.Id].ToList();
            // An application already waiting in this batch does not count against the student.
            var pending = own.FirstOrDefault(a => a.BatchId == id && SoftSkillRules.PendingStatuses.Contains(a.Status));
            var main = u.MainEducation();
            var academic = new SoftSkillAcademic(main?.Level, main?.Status, main?.CurrentYear, main?.Programme,
                institution.Id, institution.Name, institution is { IsPublic: true, IsActive: true }, u.StudentProfile?.IdentityVerified == true);
            var check = SoftSkillRules.CheckEligibility(academic, own.Where(a => a != pending).Select(a => a.Status), policy);
            return new Candidate(u, own.Any(a => a.BatchId == id && SoftSkillRules.TraineeStatuses.Contains(a.Status)), pending?.Id, check.Basis,
                Problems(u, check.Rules.Where(x => !x.Met), Problem, checklists[u.Id]), checklists[u.Id]);
        }).ToList();
    }

    protected override async Task SeatAsync(long id, University institution, IReadOnlyList<Candidate> students)
    {
        var (_, batch, group) = await MineAsync(id);
        // Those who applied keep their application; the others get one made for them.
        var seated = new List<(SoftSkillApplication App, Candidate Student)>();
        foreach (var c in students)
        {
            SoftSkillApplication app;
            if (c.Pending is { } pendingId)
            {
                app = await uow.SoftSkillApplications.GetDetailAsync(pendingId) ?? throw new NotFoundException("Application", pendingId);
            }
            else
            {
                app = new SoftSkillApplication
                {
                    BatchId = id, UniversityGroupId = group.Id, StudentId = c.User.Id, Status = ApplicationStatus.Submitted,
                    AppliedAt = clock.UtcNow, Statement = $"Assigned by {institution.Name}.", Basis = c.Basis,
                };
                await uow.SoftSkillApplications.AddAsync(app);
            }
            app.Trainee ??= new SoftSkillTrainee { UniversityGroupId = group.Id };
            workflow.SetStatus(app, batch.Status == BatchStatus.Running ? ApplicationStatus.Active : ApplicationStatus.Selected, $"Assigned by {institution.Name}");
            seated.Add((app, c));
        }
        await uow.SaveChangesAsync();

        foreach (var (app, c) in seated)
        {
            if (c.Pending is null) await StudentSoftSkillService.AttachDocumentsAsync(uow, app, c.Checklist);
            await notify.NotifyAsync(app.StudentId, "You are in a Soft Skill batch",
                $"{institution.Name} assigned you to {batch.Name}. Training: {batch.StartDate:dd MMM yyyy} – {batch.EndDate:dd MMM yyyy}.", Links.SoftSkillStudent);
        }
        await uow.SaveChangesAsync();
    }

    /// <summary>The caller's institution and one of its own batches, with the batch's single university group.</summary>
    private async Task<(University Institution, SoftSkillBatch Batch, SoftSkillUniversityGroup Group)> MineAsync(long id)
    {
        var institution = await MyInstitutionAsync();
        var batch = await uow.SoftSkillBatches.GetWithUniversityGroupsAsync(id);
        if (batch is null || batch.InstitutionId != institution.Id) throw new NotFoundException("Batch", id);
        return (institution, batch, batch.UniversityGroups.First(g => g.UniversityId == institution.Id));
    }

    private static string Problem(EligibilityRule r) => r.Id switch
    {
        "year" => $"Must be a {char.ToLowerInvariant(r.Label[0])}{r.Label[1..]} ({r.Detail.TrimEnd('.')})",
        "identity" => "Identity not verified",
        "not-done" => "Has already taken this training",
        "no-live" => "Has another Soft Skill application in progress",
        _ => r.Detail.TrimEnd('.'),
    };
}
