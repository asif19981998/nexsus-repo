using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Internships;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Internships;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Internships;

public interface IBatchService
{
    Task<List<BatchDto>> ListAsync();

    Task<BatchDto> GetAsync(long id);
    /// <summary>Made by an institution account, the batch belongs to that institution and is for its own students only.</summary>
    Task<BatchDto> CreateAsync(CreateBatchRequest request);
    Task<BatchDto> UpdateAsync(long id, UpdateBatchRequest request);
    Task<BatchDto> SetStatusAsync(long id, SetBatchStatusRequest request);
}

public sealed class BatchService(
    IUnitOfWork uow, ISetupService setup, INotificationService notify, ApplicationWorkflow workflow,
    IInstitutionScope scope) : IBatchService
{
    public async Task<List<BatchDto>> ListAsync()
    {
        var batches = await uow.Batches.ListAsync(await scope.IdAsync());
        var taken = await uow.Batches.TakenSeatsAsync();
        return batches.Select(b => ToDto(b, taken.GetValueOrDefault(b.Id))).ToList();
    }

    public async Task<BatchDto> CreateAsync(CreateBatchRequest r)
    {
        var institution = await scope.GetAsync();
        var policy = (await setup.GetSnapshotAsync()).Policy;
        var check = InternshipRules.ValidateNewBatch(
            new InternshipRules.BatchDraft(r.Name, r.Capacity, r.DurationMonths, r.MonthlyAllowance, r.ApplyFrom, r.ApplyTo, r.StartDate), policy);
        if (check.Errors.Count > 0) throw new BadRequestException(check.Errors[0]);
        BatchText.Check(r.Name, r.Note);

        var year = check.Year!.Value;
        var seq = await uow.Batches.CountInYearAsync(year, institution?.Id) + 1;
        var prefix = institution is null ? $"UGC-INT-{year}" : $"UGC-INT-{year}-U{institution.Id}";
        // A batch keeps its code when its start moves to another year, so the next number may be in use.
        while (true)
        {
            var next = $"{prefix}-B{seq}";
            if (!await uow.Batches.AnyAsync(b => b.Code == next)) break;
            seq++;
        }
        var batch = new InternshipBatch
        {
            Code = $"{prefix}-B{seq}",
            Name = r.Name!.Trim(),
            Year = year,
            Status = BatchStatus.Draft,
            Capacity = r.Capacity!.Value,
            DurationMonths = r.DurationMonths!.Value,
            MonthlyAllowance = r.MonthlyAllowance!.Value,
            ApplyFrom = r.ApplyFrom!.Value,
            ApplyTo = r.ApplyTo!.Value,
            StartDate = r.StartDate!.Value,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            InstitutionId = institution?.Id,
            Institution = institution,
        };

        await uow.Batches.AddAsync(batch);
        await uow.SaveChangesAsync();
        if (institution is not null)
            await notify.NotifyHoldersAsync(Permissions.BatchManage, null, "An institution opened an internship batch",
                $"{institution.Name} opened {batch.Name} with {batch.Capacity} seats.", $"{Links.Manage}/batches/{batch.Id}");
        await uow.SaveChangesAsync();
        return ToDto(batch, 0);
    }

    public async Task<BatchDto> GetAsync(long id)
    {
        var batch = await LoadAsync(id);
        return ToDto(batch, await uow.Batches.TakenSeatsAsync(batch.Id));
    }

    public async Task<BatchDto> UpdateAsync(long id, UpdateBatchRequest r)
    {
        var batch = await LoadAsync(id);
        if (batch.Status is BatchStatus.Completed or BatchStatus.Cancelled)
            throw new BadRequestException($"A batch in \"{batch.Status.Label()}\" can no longer be edited.");

        // Once applications close the window is history; once the batch runs, its dates are too.
        var windowLocked = batch.Status is BatchStatus.Selection or BatchStatus.Running;
        var datesLocked = batch.Status is BatchStatus.Running;
        if (windowLocked && (r.ApplyFrom != batch.ApplyFrom || r.ApplyTo != batch.ApplyTo))
            throw new BadRequestException("The application window cannot change after applications have closed.");
        if (datesLocked && (r.StartDate != batch.StartDate || r.DurationMonths != batch.DurationMonths))
            throw new BadRequestException("The start date and duration cannot change while the batch is running.");

        var policy = (await setup.GetSnapshotAsync()).Policy;

        var check = InternshipRules.ValidateNewBatch(
            new InternshipRules.BatchDraft(r.Name, r.Capacity, r.DurationMonths, r.MonthlyAllowance, r.ApplyFrom, r.ApplyTo, r.StartDate), policy);
        if (check.Errors.Count > 0) throw new BadRequestException(check.Errors[0]);
        BatchText.Check(r.Name, r.Note);

        var taken = await uow.Batches.TakenSeatsAsync(batch.Id);
        if (r.Capacity < taken)
            throw new BadRequestException($"{taken} seats are already filled; seats cannot go below that.");

        var year = check.Year!.Value;

        var name = r.Name!.Trim();
        var note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();

        // The code (UGC-INT-yyyy-Bn) is a permanent reference and stays as issued, even if the year changes.
        batch.Name = name;
        batch.Year = year;
        batch.Capacity = r.Capacity!.Value;
        batch.DurationMonths = r.DurationMonths!.Value;
        // Applies to every month not paid yet; a paid bill keeps its own copy of the amount.
        batch.MonthlyAllowance = r.MonthlyAllowance!.Value;
        batch.ApplyFrom = r.ApplyFrom!.Value;
        batch.ApplyTo = r.ApplyTo!.Value;
        batch.StartDate = r.StartDate!.Value;
        batch.Note = note;

        await uow.SaveChangesAsync();
        return ToDto(batch, taken);
    }

    public async Task<BatchDto> SetStatusAsync(long id, SetBatchStatusRequest r)
    {
        if (!StatusLabels.TryParseBatch(r.Status, out var status)) throw new BadRequestException("Unknown batch status.");
        var batch = await LoadAsync(id);

        var allowed = batch.Status switch
        {
            // An institution may assign its students itself, without taking applications, and cancel until the internship runs.
            BatchStatus.Draft when batch.InstitutionId is not null => new[] { BatchStatus.ApplicationsOpen, BatchStatus.Selection, BatchStatus.Cancelled },
            BatchStatus.Draft => [BatchStatus.ApplicationsOpen, BatchStatus.Cancelled],
            BatchStatus.ApplicationsOpen => [BatchStatus.Selection, BatchStatus.Cancelled],
            BatchStatus.Selection when batch.InstitutionId is not null => [BatchStatus.Running, BatchStatus.Cancelled],
            BatchStatus.Selection => [BatchStatus.Running],
            BatchStatus.Running => [BatchStatus.Completed],
            _ => [],
        };
        if (!allowed.Contains(status))
            throw new BadRequestException($"A batch in \"{batch.Status.Label()}\" cannot move to \"{status.Label()}\".");

        // Assigned students hold a seat from the day the batch is opened, so a cancelled institution batch must let them go.
        if (status == BatchStatus.Cancelled && batch.InstitutionId is not null) await ReleaseStudentsAsync(batch);

        batch.Status = status;
        await uow.SaveChangesAsync();
        return ToDto(batch, await uow.Batches.TakenSeatsAsync(batch.Id));
    }

    private async Task<InternshipBatch> LoadAsync(long id)
    {
        var batch = await uow.Batches.GetWithInstitutionAsync(id);
        return batch is not null && await scope.CoversAsync(batch.InstitutionId) ? batch : throw new NotFoundException("Batch", id);
    }

    private async Task ReleaseStudentsAsync(InternshipBatch batch)
    {
        var apps = await uow.Applications.ListTrackedForBatchAsync(batch.Id,
            [.. InternshipRules.PendingStatuses, ApplicationStatus.Selected, ApplicationStatus.Active]);
        if (apps.Any(a => a.Status == ApplicationStatus.Active))
            throw new BadRequestException("Students of this batch are already placed in departments. It can no longer be cancelled.");
        foreach (var app in apps)
        {
            app.RejectionReason = "The batch was cancelled.";
            workflow.SetStatus(app, ApplicationStatus.Rejected, "Batch cancelled");
            await notify.NotifyAsync(app.StudentId, "Internship batch cancelled", $"{batch.Name} was cancelled. You may apply to a later batch.", Links.Student);
        }
    }

    internal static BatchDto ToDto(InternshipBatch b, int taken) =>
        new(b.Id, b.Code, b.Name, b.Year, b.Status.Label(), b.Capacity, b.DurationMonths, b.MonthlyAllowance, b.ApplyFrom, b.ApplyTo, b.StartDate, b.Note,
            b.OverrideReason is null ? null : new BatchOverrideDto(b.OverrideReason, InternshipMapper.SplitLines(b.OverrideLimits), b.OverrideAt),
            new SeatsDto(b.Capacity, taken, Math.Max(0, b.Capacity - taken)),
            b.InstitutionId, b.Institution?.Name);
}
