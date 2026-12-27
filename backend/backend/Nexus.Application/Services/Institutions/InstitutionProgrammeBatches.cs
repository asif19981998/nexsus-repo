using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Institutions;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Institutions;

/// <summary>
/// An institution assigns its own students to a batch it opened, without an application from each. Everything else about
/// the batch goes through the programme's own services. Another institution's batch, or one of the Commission's, looks like
/// a missing one. What is the same for every programme is here: choosing students, and giving all of them a seat or none.
/// </summary>
public abstract class InstitutionProgrammeBatches(IUnitOfWork uow, ICurrentUserService me)
{
    private const int MaxAssign = 500;

    /// <summary>One of the caller's own batches.</summary>
    protected sealed record Owned(University Institution, BatchStatus Status, int Capacity, int Taken);

    protected sealed record Candidate(
        User User, bool InBatch, long? Pending, string? Basis, IReadOnlyList<string> Problems, ModuleChecklistDto Checklist);

    /// <summary>Who can join the programme, in one line.</summary>
    protected abstract Task<string> EligibilityAsync();

    /// <summary>Frees a student's seat before the training or placement starts.</summary>
    public abstract Task RemoveStudentAsync(long id, long studentId);

    /// <summary>The batch, after checking that it belongs to the caller's institution.</summary>
    protected abstract Task<Owned> OwnedAsync(long id);

    /// <summary>Checks each student against the same conditions as an own application to this programme.</summary>
    protected abstract Task<List<Candidate>> CheckAsync(long id, University institution, IReadOnlyCollection<User> users);

    /// <summary>Gives the checked students their seats. Runs in a transaction.</summary>
    protected abstract Task SeatAsync(long id, University institution, IReadOnlyList<Candidate> students);

    /// <summary>The institution's students outside the batch, those who can be assigned first.</summary>
    public async Task<InstitutionBatchCandidatesDto> ListCandidatesAsync(long id, string? search)
    {
        var batch = await OwnedAsync(id);
        var users = (await uow.Users.ListStudentsOfInstitutionAsync(batch.Institution.Id, search)).Select(r => r.User).ToList();
        var students = (await CheckAsync(id, batch.Institution, users))
            .Where(c => !c.InBatch)
            .OrderBy(c => c.Problems.Count > 0).ThenBy(c => c.Pending is null).ThenBy(c => c.User.FullName)
            .Select(c =>
            {
                var main = c.User.MainEducation();
                return new InstitutionBatchCandidateDto(c.User.Id, c.User.FullName, c.User.Email!, main?.Programme, main?.CurrentYear, c.Pending is not null, c.Problems);
            })
            .ToList();
        return new InstitutionBatchCandidatesDto(await EligibilityAsync(), students);
    }

    /// <summary>Gives every student in the request a seat, or none of them when one cannot have it.</summary>
    public async Task AssignAsync(long id, AssignStudentsRequest r)
    {
        var batch = await OwnedAsync(id);
        if (!CanAssign(batch.Status)) throw new BadRequestException($"Students cannot be assigned: the batch is {batch.Status.Label()}.");
        var ids = r.StudentIds.Distinct().ToList();
        if (ids.Count == 0) throw new BadRequestException("Choose at least one student.");
        if (ids.Count > MaxAssign) throw new BadRequestException($"Assign at most {MaxAssign} students at a time.");

        await using var tx = await uow.BeginTransactionAsync();
        var users = (await uow.Users.ListStudentsOfInstitutionAsync(batch.Institution.Id, null, ids)).Select(x => x.User).ToList();
        if (users.Count != ids.Count) throw new NotFoundException("Student", ids.Except(users.Select(u => u.Id)).First());
        var students = await CheckAsync(id, batch.Institution, users);
        var refused = students.Where(c => c.InBatch || c.Problems.Count > 0)
            .Select(c => $"{c.User.FullName}: {(c.InBatch ? "Already in this batch" : string.Join("; ", c.Problems))}").ToList();
        if (refused.Count > 0)
            throw new BadRequestException(refused.Count == 1 ? refused[0] : $"{refused.Count} students cannot be assigned. {refused[0]}.", "not_assignable", refused);

        var left = batch.Capacity - batch.Taken;
        if (students.Count > left)
            throw new BadRequestException($"{Math.Max(0, left)} of {batch.Capacity} seats are free and you chose {students.Count} students. Add seats or choose fewer.");

        await SeatAsync(id, batch.Institution, students);
        await tx.CommitAsync();
    }

    // ---------- shared helpers ----------

    protected Task<University> MyInstitutionAsync() => InstitutionStudentService.InstitutionOfAsync(uow, me);

    private static bool CanAssign(BatchStatus s) =>
        s is BatchStatus.Draft or BatchStatus.ApplicationsOpen or BatchStatus.Selection or BatchStatus.Running;

    /// <summary>The reasons that hold for every programme, around the programme's own unmet rules.</summary>
    protected static List<string> Problems(User u, IEnumerable<EligibilityRule> unmet, Func<EligibilityRule, string> text, ModuleChecklistDto checklist)
    {
        var problems = new List<string>();
        if (!u.IsActive) problems.Add("Account is deactivated");
        var failed = unmet.ToList();
        // A student in the programme or finished also counts as "in progress"; one reason is enough.
        if (failed.Any(x => x.Id == "not-done")) failed.RemoveAll(x => x.Id == "no-live");
        problems.AddRange(failed.Select(text));
        if (!checklist.Ready) problems.Add($"Documents to verify: {string.Join(", ", checklist.Missing)}");
        return problems;
    }
}
