using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Internships;
using Nexus.Application.Dtos.SoftSkills;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.SoftSkills;

/// <summary>Batches (cl.8) and the university group of each taking part university, with its own number of seats (cl.12 গ).</summary>
public interface ISoftSkillBatchService
{
    Task<List<SoftSkillBatchDto>> ListAsync();
    Task<SoftSkillBatchDto> GetAsync(long id);
    /// <summary>Made by an institution account, the batch belongs to that institution, with one university group: its own.</summary>
    Task<SoftSkillBatchDto> CreateAsync(CreateSoftSkillBatchRequest request);

    Task<SoftSkillBatchDto> UpdateAsync(long id, UpdateSoftSkillBatchRequest request);
    Task<SoftSkillBatchDto> SetStatusAsync(long id, SetBatchStatusRequest request);
    Task<SoftSkillBatchDto> AddUniversityGroupAsync(long batchId, UniversityGroupRequest request);
    Task<SoftSkillBatchDto> UpdateUniversityGroupAsync(long universityGroupId, UniversityGroupRequest request);
    Task<SoftSkillBatchDto> RemoveUniversityGroupAsync(long universityGroupId);
    Task<SoftSkillBatchDto> SetCoordinatorAsync(long universityGroupId, SetCoordinatorRequest request);
}

public sealed class SoftSkillBatchService(
    IUnitOfWork uow, ISoftSkillSetupService setup,
    INotificationService notify, SoftSkillWorkflow workflow, IInstitutionScope scope) : ISoftSkillBatchService
{
    public async Task<List<SoftSkillBatchDto>> ListAsync()
    {
        var batches = await uow.SoftSkillBatches.ListAsync(await scope.IdAsync());
        var taken = await uow.SoftSkillBatches.TakenSeatsByUniversityGroupAsync();
        return batches.Select(b => SoftSkillMapper.Batch(b, taken)).ToList();
    }

    public async Task<SoftSkillBatchDto> CreateAsync(CreateSoftSkillBatchRequest r)
    {
        var institution = await scope.GetAsync();
        if (institution is not null) r.UniversityIds = [institution.Id];
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var check = SoftSkillRules.ValidateNewBatch(new SoftSkillRules.BatchDraft(r.Name, r.MonthlyStipend, r.ApplyFrom, r.ApplyTo, r.StartDate), policy);
        if (check.Errors.Count > 0) throw new BadRequestException(check.Errors[0]);
        BatchText.Check(r.Name, r.Note);
        // Every university starts with the same seats; each can be changed on its own afterwards.
        var capacity = r.UniversityIds.Count > 0 ? Seats(r.SeatsPerUniversity) : 0;

        var universities = (await uow.Universities.ListAsync(activeOnly: true)).ToDictionary(u => u.Id);
        var ids = r.UniversityIds.Distinct().ToList();
        foreach (var id in ids)
        {
            if (!universities.TryGetValue(id, out var u)) throw new BadRequestException("Choose universities from the list.");
            if (!u.IsPublic) throw new BadRequestException($"{u.Name} is not a public university (cl.3).");
        }

        var year = check.Year!.Value;
        var prefix = institution is null ? $"UGC-SSK-{year}-B" : $"UGC-SSK-{year}-U{institution.Id}-B";
        var seq = await uow.SoftSkillBatches.CountInYearAsync(year, institution?.Id) + 1;
        // A batch keeps its code when its start moves to another year, so the next number may be in use.
        while (true)
        {
            var next = $"{prefix}{seq}";
            if (!await uow.SoftSkillBatches.AnyAsync(b => b.Code == next)) break;
            seq++;
        }
        var batch = new SoftSkillBatch
        {
            Code = $"{prefix}{seq}",
            InstitutionId = institution?.Id,
            Name = r.Name!.Trim(),
            Year = year,
            Status = BatchStatus.Draft,
            ApplyFrom = r.ApplyFrom!.Value,
            ApplyTo = r.ApplyTo!.Value,
            StartDate = r.StartDate!.Value,
            EndDate = check.EndDate!.Value,
            MonthlyStipend = r.MonthlyStipend!.Value,
            Note = Clean(r.Note),
        };
        foreach (var id in ids)
            batch.UniversityGroups.Add(new SoftSkillUniversityGroup { UniversityId = id, Capacity = capacity });

        await uow.SoftSkillBatches.AddAsync(batch);
        await uow.SaveChangesAsync();
        if (institution is not null)
            await notify.NotifyHoldersAsync(Permissions.SoftSkill.BatchManage, null, "An institution opened a Soft Skill batch",
                $"{institution.Name} opened {batch.Name} with {capacity} seats.", $"{Links.SoftSkillManage}/batches/{batch.Id}");
        await uow.SaveChangesAsync();
        return await DtoAsync(batch.Id);
    }

    public async Task<SoftSkillBatchDto> GetAsync(long id)
    {
        await LoadAsync(id);
        return await DtoAsync(id);
    }

    public async Task<SoftSkillBatchDto> UpdateAsync(long id, UpdateSoftSkillBatchRequest r)
    {
        var batch = await LoadAsync(id);
        if (batch.Status is BatchStatus.Completed or BatchStatus.Cancelled)
            throw new BadRequestException($"A batch in \"{batch.Status.Label()}\" can no longer be edited.");

        // Once applications close the window is history; once training runs, its dates are too.
        var windowLocked = batch.Status is BatchStatus.Selection or BatchStatus.Running;
        if (windowLocked && (r.ApplyFrom != batch.ApplyFrom || r.ApplyTo != batch.ApplyTo))
            throw new BadRequestException("The application window cannot change after applications have closed.");
        if (batch.Status == BatchStatus.Running && r.StartDate != batch.StartDate)
            throw new BadRequestException("The start date cannot change while the training is running.");

        var policy = (await setup.GetSnapshotAsync()).Policy;
        var check = SoftSkillRules.ValidateNewBatch(new SoftSkillRules.BatchDraft(r.Name, r.MonthlyStipend, r.ApplyFrom, r.ApplyTo, r.StartDate), policy);
        if (check.Errors.Count > 0) throw new BadRequestException(check.Errors[0]);
        BatchText.Check(r.Name, r.Note);

        var start = r.StartDate!.Value;
        var end = check.EndDate!.Value;
        if (start != batch.StartDate || end != batch.EndDate)
        {
            // Sessions and visits must stay inside the training (cl.8).
            var outside = await uow.SoftSkillBatches.CountDatedWorkOutsideAsync(batch.Id, start, end);
            if (outside > 0)
                throw new BadRequestException(
                    $"{outside} planned session{(outside > 1 ? "s or visits fall" : " or visit falls")} outside {start:dd MMM yyyy} – {end:dd MMM yyyy}. Move or cancel them first.");
        }

        var name = r.Name!.Trim();
        var note = Clean(r.Note);

        // The code (UGC-SSK-yyyy-Bn) is a permanent reference and stays as issued, even if the year changes.
        batch.Name = name;
        batch.Year = check.Year!.Value;
        batch.ApplyFrom = r.ApplyFrom!.Value;
        batch.ApplyTo = r.ApplyTo!.Value;
        batch.StartDate = start;
        batch.EndDate = end;
        // Applies to every month not paid yet; a paid stipend keeps its amount.
        batch.MonthlyStipend = r.MonthlyStipend!.Value;
        batch.Note = note;

        await uow.SaveChangesAsync();
        return await DtoAsync(batch.Id);
    }

    public async Task<SoftSkillBatchDto> SetStatusAsync(long id, SetBatchStatusRequest r)
    {
        if (!StatusLabels.TryParseBatch(r.Status, out var status)) throw new BadRequestException("Unknown batch status.");
        await LoadAsync(id);
        var batch = (await uow.SoftSkillBatches.GetWithUniversityGroupsAsync(id))!;

        var allowed = batch.Status switch
        {
            // An institution may assign its students itself, without taking applications.
            BatchStatus.Draft when batch.InstitutionId is not null => new[] { BatchStatus.ApplicationsOpen, BatchStatus.Selection, BatchStatus.Cancelled },
            BatchStatus.Draft => new[] { BatchStatus.ApplicationsOpen, BatchStatus.Cancelled },
            BatchStatus.ApplicationsOpen => [BatchStatus.Selection, BatchStatus.Cancelled],
            BatchStatus.Selection => [BatchStatus.Running, BatchStatus.Cancelled],
            BatchStatus.Running => [BatchStatus.Completed],
            _ => [],
        };
        if (!allowed.Contains(status))
            throw new BadRequestException($"A batch in \"{batch.Status.Label()}\" cannot move to \"{status.Label()}\".");
        if (status == BatchStatus.ApplicationsOpen && batch.UniversityGroups.Count == 0)
            throw new BadRequestException("Add at least one university before opening applications.");

        batch.Status = status;

        // What the batch's move means for its applications.
        switch (status)
        {
            case BatchStatus.Running:
                foreach (var app in await uow.SoftSkillApplications.ListTrackedForBatchAsync(id, [ApplicationStatus.Selected]))
                {
                    workflow.SetStatus(app, ApplicationStatus.Active, "Training started");
                    await notify.NotifyAsync(app.StudentId, "Soft Skill training has started", $"{batch.Name} starts on {batch.StartDate:dd MMM yyyy}.", Links.SoftSkillStudent);
                }
                foreach (var app in await uow.SoftSkillApplications.ListTrackedForBatchAsync(id, SoftSkillRules.PendingStatuses))
                    workflow.SetStatus(app, ApplicationStatus.Rejected, "Not selected for this batch");
                break;
            case BatchStatus.Completed:
                foreach (var app in await uow.SoftSkillApplications.ListTrackedForBatchAsync(id, [ApplicationStatus.Active]))
                    workflow.SetStatus(app, ApplicationStatus.Completed, "Training period over");
                break;
            case BatchStatus.Cancelled:
                foreach (var app in await uow.SoftSkillApplications.ListTrackedForBatchAsync(id, [.. SoftSkillRules.PendingStatuses, ApplicationStatus.Selected]))
                {
                    app.RejectionReason = "The batch was cancelled.";
                    workflow.SetStatus(app, ApplicationStatus.Rejected, "Batch cancelled");
                    await notify.NotifyAsync(app.StudentId, "Soft Skill batch cancelled", $"{batch.Name} was cancelled. You may apply to a later batch.", Links.SoftSkillStudent);
                }
                break;
        }

        await uow.SaveChangesAsync();
        return await DtoAsync(batch.Id);
    }

    public async Task<SoftSkillBatchDto> AddUniversityGroupAsync(long batchId, UniversityGroupRequest r)
    {
        await LoadAsync(batchId);
        var batch = (await uow.SoftSkillBatches.GetWithUniversityGroupsAsync(batchId))!;
        if (batch.Status is not (BatchStatus.Draft or BatchStatus.ApplicationsOpen))
            throw new BadRequestException("Universities can be added only before selection starts.");
        if (batch.InstitutionId is not null) throw new BadRequestException("This batch belongs to one institution; other universities cannot join it.");
        var university = await uow.Universities.GetByIdAsync(r.UniversityId ?? 0);
        if (university is null || !university.IsActive) throw new BadRequestException("Choose a university from the list.");
        if (!university.IsPublic) throw new BadRequestException($"{university.Name} is not a public university (cl.3).");
        if (batch.UniversityGroups.Any(c => c.UniversityId == university.Id)) throw new ConflictException($"{university.Name} is already in this batch.");

        BatchText.CheckVenue(r.Venue);
        var universityGroup = new SoftSkillUniversityGroup { UniversityId = university.Id, Venue = Clean(r.Venue), Capacity = Seats(r.Capacity) };
        batch.UniversityGroups.Add(universityGroup);
        await uow.SaveChangesAsync();
        return await DtoAsync(batch.Id);
    }

    public async Task<SoftSkillBatchDto> UpdateUniversityGroupAsync(long universityGroupId, UniversityGroupRequest r)
    {
        var universityGroup = await UniversityGroupAsync(universityGroupId);
        BatchText.CheckVenue(r.Venue);
        if (r.Capacity is not null)
        {
            var seats = Seats(r.Capacity);
            var taken = await uow.SoftSkillBatches.TakenSeatsAsync(universityGroup.Id);
            if (seats < taken) throw new BadRequestException($"{taken} students are already selected here; seats cannot go below that.");
            universityGroup.Capacity = seats;
        }
        if (r.Venue is not null) universityGroup.Venue = Clean(r.Venue);
        await uow.SaveChangesAsync();
        return await DtoAsync(universityGroup.BatchId);
    }

    public async Task<SoftSkillBatchDto> RemoveUniversityGroupAsync(long universityGroupId)
    {
        var universityGroup = await UniversityGroupAsync(universityGroupId);
        var batch = await uow.SoftSkillBatches.GetWithUniversityGroupsAsync(universityGroup.BatchId) ?? throw new NotFoundException("Batch", universityGroup.BatchId);
        if (batch.Status is not (BatchStatus.Draft or BatchStatus.ApplicationsOpen))
            throw new BadRequestException("Universities can be removed only before selection starts.");
        if (batch.InstitutionId is not null) throw new BadRequestException("This batch belongs to the institution. Cancel the batch instead.");
        if (await uow.SoftSkillApplications.AnyAsync(a => a.UniversityGroupId == universityGroup.Id))
            throw new ConflictException("Students have applied at this university, so it cannot be removed. Cancel the batch instead.");
        uow.SoftSkillUniversityGroups.Remove(universityGroup);
        await uow.SaveChangesAsync();
        return await DtoAsync(batch.Id);
    }

    public async Task<SoftSkillBatchDto> SetCoordinatorAsync(long universityGroupId, SetCoordinatorRequest r)
    {
        var universityGroup = await UniversityGroupAsync(universityGroupId);
        if (r.CoordinatorId is not { } userId)
        {
            universityGroup.CoordinatorId = null;
        }
        else
        {
            // cl.12 (গ): the university nominates one of its own teachers; here an approved trainer of that university.
            var trainer = await uow.SoftSkillTrainers.GetForUserAsync(userId);
            if (trainer is null || trainer.Status != TrainerStatus.Approved)
                throw new BadRequestException("The coordinator must be an approved trainer.");
            if (trainer.UniversityId != universityGroup.UniversityId)
                throw new BadRequestException("The coordinator must teach at this university group's university.");
            universityGroup.CoordinatorId = userId;
            await notify.NotifyAsync(userId, "You coordinate a Soft Skill university group", "Plan the sessions and follow attendance for your university's university group.", Links.SoftSkillUniversityGroup(universityGroup.Id));
        }
        await uow.SaveChangesAsync();
        return await DtoAsync(universityGroup.BatchId);
    }

    // ---------- helpers ----------

    private async Task<SoftSkillBatch> LoadAsync(long id)
    {
        var batch = await uow.SoftSkillBatches.GetByIdAsync(id);
        return batch is not null && await scope.CoversAsync(batch.InstitutionId) ? batch : throw new NotFoundException("Batch", id);
    }

    private async Task<SoftSkillUniversityGroup> UniversityGroupAsync(long id)
    {
        var group = await uow.SoftSkillUniversityGroups.GetByIdAsync(id);
        var batch = group is null ? null : await uow.SoftSkillBatches.GetByIdAsync(group.BatchId);
        return batch is not null && await scope.CoversAsync(batch.InstitutionId) ? group! : throw new NotFoundException("University group", id);
    }

    private static int Seats(int? seats) => seats is { } n and >= 1 ? n : throw new BadRequestException("Enter the number of seats, at least 1.");

    private async Task<SoftSkillBatchDto> DtoAsync(long batchId)
    {
        var batch = (await uow.SoftSkillBatches.ListAsync()).First(b => b.Id == batchId);
        return SoftSkillMapper.Batch(batch, await uow.SoftSkillBatches.TakenSeatsByUniversityGroupAsync());
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
