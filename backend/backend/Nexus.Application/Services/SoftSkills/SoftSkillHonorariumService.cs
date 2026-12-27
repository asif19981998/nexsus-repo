using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Internships;
using Nexus.Application.Dtos.SoftSkills;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Users;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.SoftSkills;

/// <summary>
/// cl.17: honoraria of trainers (per session held), coordinators (per university group, once the final report is sent) and
/// monitors (per visit reported), at the rates the Commission sets from the government's notices.
/// What is due is worked out from those records; paying fixes the amount and issues a slip.
/// </summary>
public interface ISoftSkillHonorariumService
{
    Task<List<HonorariumRowDto>> ListAsync(long? batchId, string? status, string? kind);

    /// <summary>The caller's own honoraria (trainer, coordinator or monitor).</summary>
    Task<List<HonorariumRowDto>> ListMineAsync();

    /// <summary>Step one: the amount at today's rate is approved. Whoever approves cannot pay it.</summary>
    Task<HonorariumRowDto> ApproveAsync(string kind, long sourceId);

    /// <summary>Takes an approval back before the payment, with a reason; the approver is told.</summary>
    Task<HonorariumRowDto> SendBackAsync(string kind, long sourceId, ReasonRequest request);

    /// <summary>Step two; at the Commission by another account.</summary>
    Task<HonorariumRowDto> PayAsync(string kind, long sourceId, PaymentRequest payment);
    Task<HonorariumRatesDto> GetRatesAsync();
    Task<HonorariumRatesDto> SetRatesAsync(HonorariumRatesRequest request);
}

public static class HonorariumStatus
{
    public const string RateNotSet = "Rate not set";
    public const string AwaitingApproval = "Awaiting approval";
    public const string ReadyToPay = "Ready to pay";
    public const string Paid = "Paid";
}

public sealed class SoftSkillHonorariumService(
    IUnitOfWork uow, IRepository<SoftSkillPolicy> policies, ICurrentUserService me, IClock clock,
    INotificationService notify, IPayoutService payouts,
    IInstitutionScope scope) : ISoftSkillHonorariumService
{
    private const decimal MaxRate = 1_000_000;

    public async Task<List<HonorariumRowDto>> ListAsync(long? batchId, string? status, string? kind)
    {
        var rows = await BuildAsync(batchId, null);
        if (!string.IsNullOrWhiteSpace(status) && status != "all") rows = rows.Where(r => string.Equals(r.Status, status, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(kind) && kind != "all") rows = rows.Where(r => string.Equals(r.Kind, kind, StringComparison.OrdinalIgnoreCase)).ToList();
        return rows;
    }

    public async Task<List<HonorariumRowDto>> ListMineAsync() => await BuildAsync(null, me.RequireUserId());

    private const string TabLink = $"{Links.SoftSkillManage}?tab=honorarium";

    public async Task<HonorariumRowDto> ApproveAsync(string kind, long sourceId)
    {
        var (k, row, record) = await LoadAsync(kind, sourceId);
        if (row.Status == HonorariumStatus.ReadyToPay) throw new ConflictException("This payment is already approved.");
        if (record is null)
        {
            record = new SoftSkillHonorarium { Kind = k, SourceId = sourceId, SlipNumber = SoftSkillHonorarium.SlipNumberFor(k, sourceId) };
            await uow.SoftSkillHonoraria.AddAsync(record);
        }
        // An earlier approval may name another person or amount: the trainer was replaced or the rate changed.
        record.PersonId = row.Person.Id;
        record.UniversityGroupId = row.UniversityGroupId;
        record.Amount = row.Amount;
        PayoutRules.Approve(record, row.Amount, me.RequireUserId(), me.FullName, clock.UtcNow);
        await notify.NotifyHoldersAsync(Permissions.SoftSkill.HonorariumPay, await InstitutionOfAsync(row), "Honorarium ready to pay",
            $"{row.Person.Name}, {row.Description} (BDT {row.Amount:N0}) is approved by {me.FullName} and can be paid.", TabLink);
        await uow.SaveChangesAsync();
        return await RowAsync(row);
    }

    public async Task<HonorariumRowDto> SendBackAsync(string kind, long sourceId, ReasonRequest request)
    {
        var reason = PayoutRules.SendBackReason(request.Reason);
        var (k, row, record) = await LoadAsync(kind, sourceId);
        if (row.Status != HonorariumStatus.ReadyToPay || record is null) throw new BadRequestException("Only an approved payment can be sent back.");
        if (record.ApprovedById is { } approver && approver != me.UserId)
            await notify.NotifyAsync(approver, "Payment sent back", $"{row.Person.Name}'s honorarium for {row.Description}: {reason}", TabLink);
        PayoutRules.ClearApproval(record);
        await uow.SaveChangesAsync();
        return await RowAsync(row);
    }

    /// <summary>An unpaid honorarium the caller covers, with its record (tracked) once it has been approved.</summary>
    private async Task<(HonorariumKind Kind, HonorariumRowDto Row, SoftSkillHonorarium? Record)> LoadAsync(string kind, long sourceId)
    {
        if (!Enum.TryParse<HonorariumKind>(kind, true, out var k) || !Enum.IsDefined(k)) throw new BadRequestException("Unknown honorarium kind.");
        var row = (await BuildAsync(null, null)).FirstOrDefault(r => r.Kind == k.ToString() && r.SourceId == sourceId)
            ?? throw new NotFoundException("Honorarium", $"{k} {sourceId}");
        if (row.Status == HonorariumStatus.Paid) throw new ConflictException("This honorarium is already paid.");
        if (row.Status == HonorariumStatus.RateNotSet) throw new BadRequestException("The Commission has not set this honorarium's rate yet (cl.17).");
        var found = await uow.SoftSkillHonoraria.GetSingleAsync(h => h.Kind == k && h.SourceId == sourceId);
        return (k, row, found is null ? null : await uow.SoftSkillHonoraria.GetByIdAsync(found.Id));
    }

    private async Task<long?> InstitutionOfAsync(HonorariumRowDto row) =>
        await uow.SoftSkillUniversityGroups.GetByIdAsync(row.UniversityGroupId) is { } g ? (await uow.SoftSkillBatches.GetByIdAsync(g.BatchId))?.InstitutionId : null;

    private async Task<HonorariumRowDto> RowAsync(HonorariumRowDto row) =>
        (await BuildAsync(null, row.Person.Id)).First(r => r.Kind == row.Kind && r.SourceId == row.SourceId);

    public async Task<HonorariumRowDto> PayAsync(string kind, long sourceId, PaymentRequest payment)
    {
        var (k, row, paid) = await LoadAsync(kind, sourceId);
        if (row.Status != HonorariumStatus.ReadyToPay || paid is null) throw new BadRequestException("This payment is not approved yet.");
        PayoutRules.RequireOtherPayer(paid, me.RequireUserId(), await scope.IdAsync());

        var (account, reference, proof) = await payouts.PrepareAsync(row.Person.Id, row.Person.Name, payment);
        paid.PaidAt = clock.UtcNow;
        paid.PaidById = me.UserId;
        paid.PaidByName = me.FullName;
        PayoutRules.Apply(paid, account, reference, proof);
        await notify.NotifyAsync(row.Person.Id, "Honorarium paid",
            $"{row.Amount:N0} BDT for {row.Description} ({row.University}) is paid to {paid.PaidToMasked}, reference {reference}. Slip {paid.SlipNumber}.",
            k == HonorariumKind.MonitoringVisit ? Links.SoftSkillMonitoring : Links.SoftSkillTrainer);
        try
        {
            await uow.SaveChangesAsync();
        }
        catch
        {
            payouts.Discard(proof);
            throw;
        }
        return await RowAsync(row);
    }

    public async Task<HonorariumRatesDto> GetRatesAsync()
    {
        var p = await uow.SoftSkillSetup.GetPolicyAsync();
        return new HonorariumRatesDto(p.TrainerRatePerSession, p.CoordinatorRatePerUniversityGroup, p.ExpertRatePerVisit);
    }

    public async Task<HonorariumRatesDto> SetRatesAsync(HonorariumRatesRequest r)
    {
        decimal Rate(decimal? value, string name) =>
            value is { } v && v >= 0 && v <= MaxRate ? Math.Round(v, 2) : throw new BadRequestException($"Enter the {name} rate, 0 or more.");
        var current = await uow.SoftSkillSetup.GetPolicyAsync();
        var policy = current.Id == 0 ? null : await policies.GetByIdAsync(current.Id);
        if (policy is null)
        {
            policy = new SoftSkillPolicy();
            await policies.AddAsync(policy);
        }
        policy.TrainerRatePerSession = Rate(r.TrainerPerSession, "trainer");
        policy.CoordinatorRatePerUniversityGroup = Rate(r.CoordinatorPerUniversityGroup, "coordinator");
        policy.ExpertRatePerVisit = Rate(r.ExpertPerVisit, "monitor");
        await uow.SaveChangesAsync();
        return new HonorariumRatesDto(policy.TrainerRatePerSession, policy.CoordinatorRatePerUniversityGroup, policy.ExpertRatePerVisit);
    }

    // ---------- helpers ----------

    /// <summary>Every honorarium due or paid, from held sessions, reported university groups and visits, plus the recorded (approved or paid) rows.</summary>
    private async Task<List<HonorariumRowDto>> BuildAsync(long? batchId, long? personId)
    {
        var policy = await uow.SoftSkillSetup.GetPolicyAsync();
        var institutionId = await scope.IdAsync();
        var recorded = (await uow.SoftSkillHonoraria.ListRecordedAsync(batchId, personId, institutionId)).ToDictionary(h => (h.Kind, h.SourceId));
        var used = new HashSet<(HonorariumKind, long)>();
        var rows = new List<HonorariumRowDto>();

        HonorariumRowDto Row(HonorariumKind kind, long sourceId, Domain.Entities.Identity.User person, string role, SoftSkillUniversityGroup c, DateOnly date, string description, decimal rate)
        {
            var p = recorded.GetValueOrDefault((kind, sourceId));
            var isPaid = p?.PaidAt is not null;
            if (isPaid) used.Add((kind, sourceId));
            // Until it is paid the amount follows the rate, and an approval holds only for this person at this amount.
            var due = (int)Math.Round(rate);
            var approved = !isPaid && p?.PersonId == person.Id && PayoutRules.IsApproved(p, due);
            var status = isPaid ? HonorariumStatus.Paid : rate <= 0 ? HonorariumStatus.RateNotSet : approved ? HonorariumStatus.ReadyToPay : HonorariumStatus.AwaitingApproval;
            return new HonorariumRowDto(kind.ToString(), sourceId, SoftSkillMapper.PersonRef(person), role, c.Id, c.University.Name, c.Batch.Code,
                date, description, isPaid ? p!.Amount : due, status, p?.PaidAt, p?.PaidByName, isPaid ? p!.SlipNumber : null,
                Payment: PayoutRules.Info(p, PayoutRules.HonorariumProofUrl(kind.ToString(), sourceId)),
                Approval: isPaid || approved ? PayoutRules.Approval(p) : null);
        }

        foreach (var s in await uow.SoftSkillHonoraria.ListHeldSessionsAsync(batchId, personId, institutionId))
            rows.Add(Row(HonorariumKind.Session, s.Id, s.Trainer, "Trainer", s.UniversityGroup, s.Date,
                $"{s.Topic.Name}, {SoftSkillMapper.Time(s.StartTime)}–{SoftSkillMapper.Time(s.EndTime)}", policy.TrainerRatePerSession));
        foreach (var c in await uow.SoftSkillHonoraria.ListReportedUniversityGroupsAsync(batchId, personId, institutionId))
            rows.Add(Row(HonorariumKind.Coordination, c.Id, c.Coordinator!, "Coordinator", c, DateOnly.FromDateTime(c.FinalReportAt!.Value.AddHours(6)),
                $"Coordinated {c.Batch.Name}", policy.CoordinatorRatePerUniversityGroup));
        foreach (var v in await uow.SoftSkillHonoraria.ListSubmittedVisitsAsync(batchId, personId, institutionId))
            rows.Add(Row(HonorariumKind.MonitoringVisit, v.Id, v.Monitor, "Monitor", v.UniversityGroup, v.VisitedOn ?? v.PlannedOn,
                "Monitoring visit", policy.ExpertRatePerVisit));

        // Paid to someone the source no longer names (a coordinator replaced later): still the person's payment.
        foreach (var p in recorded.Values.Where(p => p.PaidAt is not null && !used.Contains((p.Kind, p.SourceId))))
            rows.Add(new HonorariumRowDto(p.Kind.ToString(), p.SourceId, SoftSkillMapper.PersonRef(p.Person), p.Kind switch
                {
                    HonorariumKind.Session => "Trainer",
                    HonorariumKind.Coordination => "Coordinator",
                    _ => "Monitor",
                }, p.UniversityGroupId, p.UniversityGroup.University.Name, p.UniversityGroup.Batch.Code, DateOnly.FromDateTime(p.PaidAt!.Value.AddHours(6)), "Paid earlier",
                p.Amount, HonorariumStatus.Paid, p.PaidAt, p.PaidByName, p.SlipNumber,
                Payment: PayoutRules.Info(p, PayoutRules.HonorariumProofUrl(p.Kind.ToString(), p.SourceId)), Approval: PayoutRules.Approval(p)));

        var payout = await payouts.MaskedForAsync(rows.Select(r => r.Person.Id));
        return rows.Select(r => r with { PayoutTo = payout.GetValueOrDefault(r.Person.Id) })
            .OrderBy(r => r.Status == HonorariumStatus.Paid ? 1 : 0).ThenByDescending(r => r.Date).ThenBy(r => r.Person.Name).ToList();
    }
}
