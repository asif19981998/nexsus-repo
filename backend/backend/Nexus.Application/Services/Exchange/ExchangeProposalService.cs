using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Exchange;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Application.Services.Users;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Exchange;
using Nexus.Domain.Enums;
using P = Nexus.Application.Security.Permissions.Exchange;
using S = Nexus.Domain.Enums.ExchangeProposalStatus;

namespace Nexus.Application.Services.Exchange;

/// <summary>
/// National and Diaspora Exchange Program. An institution sends the Commission a course by an outside lecturer; the
/// Commission accepts or rejects it. Accepted, it is locked, and the Commission
/// sends the amount to the institution's bank account. An institution sees only its own.
/// </summary>
public interface IExchangeProposalService
{
    Task<List<ExchangeProposalDto>> ListAsync();
    Task<ExchangeProposalDto> SendAsync(ExchangeProposalRequest request, IncomingFile? cv);

    /// <summary>Changes it before it is accepted. A rejected one goes to the Commission again. No file keeps the CV it has.</summary>
    Task<ExchangeProposalDto> UpdateAsync(long id, ExchangeProposalRequest request, IncomingFile? cv);
    Task DeleteAsync(long id);
    Task<ExchangeProposalDto> AcceptAsync(long id, ExchangeDecisionRequest request);
    Task<ExchangeProposalDto> RejectAsync(long id, ExchangeDecisionRequest request);

    /// <summary>The bank account to pay for this course, shown to whoever pays.</summary>
    Task<PayoutAccountDto> GetBankAccountAsync(long id);

    /// <summary>Records the transfer to the institution. Whoever accepted the course may do it too.</summary>
    Task<ExchangeProposalDto> PayAsync(long id, PaymentRequest payment);
    Task<DocumentFile> OpenProofAsync(long id);

    /// <summary>The lecturer's CV, for the institution that sent the course and the Commission.</summary>
    Task<DocumentFile> OpenCvAsync(long id);
}

public sealed class ExchangeProposalService(
    IUnitOfWork uow, ICurrentUserService me, IClock clock, IInstitutionScope scope,
    INotificationService notify, IPayoutService payouts, IInstitutionBankAccountService bankAccounts, IDocumentStorage storage) : IExchangeProposalService
{
    public const long MaxCvBytes = 5 * 1024 * 1024;
    private const string Entity = "ExchangeProposal";
    private const int MaxClasses = 500;
    private const int MaxStudents = 10_000;
    private const decimal MaxHoursPerClass = 12;
    private const int MaxAmount = 100_000_000;

    public async Task<List<ExchangeProposalDto>> ListAsync() =>
        (await uow.ExchangeProposals.ListAsync(await scope.IdAsync())).Select(Dto).ToList();

    public async Task<ExchangeProposalDto> SendAsync(ExchangeProposalRequest request, IncomingFile? cv)
    {
        var institution = await scope.GetAsync() ?? throw new ForbiddenException("Only an institution can send a course.");
        var p = Read(request);
        p.InstitutionId = institution.Id;
        p.SentAt = clock.UtcNow;
        await SaveCvAsync(p, cv);
        try
        {
            await using var tx = await uow.BeginTransactionAsync();
            await uow.ExchangeProposals.AddAsync(p);
            await uow.SaveChangesAsync(); // the link needs the id
            await TellCommissionAsync(p, institution.Name);
            await uow.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            storage.Delete(p.CvStoredName!);
            throw;
        }
        return Dto((await uow.ExchangeProposals.GetWithInstitutionAsync(p.Id))!);
    }

    public async Task<ExchangeProposalDto> UpdateAsync(long id, ExchangeProposalRequest request, IncomingFile? cv)
    {
        var p = await LoadUnlockedAsync(id);
        var r = Read(request);
        p.LecturerName = r.LecturerName;
        p.LecturerExpertise = r.LecturerExpertise;
        p.LecturerCountry = r.LecturerCountry;
        p.IsDiaspora = r.IsDiaspora;
        p.Topic = r.Topic;
        p.Outline = r.Outline;
        p.Purpose = r.Purpose;
        p.Audience = r.Audience;
        p.StudentCount = r.StudentCount;
        p.Mode = r.Mode;
        p.StartDate = r.StartDate;
        p.EndDate = r.EndDate;
        p.ClassCount = r.ClassCount;
        p.HoursPerClass = r.HoursPerClass;
        p.Amount = r.Amount;
        p.Note = r.Note;
        p.Revision++;
        var oldCv = p.CvStoredName;
        if (cv is not null || oldCv is null) await SaveCvAsync(p, cv);
        var cvChanged = p.CvStoredName != oldCv;
        try
        {
            if (p.Status == S.Rejected)
            {
                p.Status = S.Submitted;
                p.SentAt = clock.UtcNow;
                p.DecidedAt = null;
                p.DecidedByName = null;
                p.RejectReason = null;
                await TellCommissionAsync(p, p.Institution.Name);
            }
            await uow.SaveChangesAsync();
        }
        catch
        {
            if (cvChanged) storage.Delete(p.CvStoredName!);
            throw;
        }
        if (cvChanged && oldCv is not null) storage.Delete(oldCv);
        return Dto(p);
    }

    public async Task DeleteAsync(long id)
    {
        var p = await LoadUnlockedAsync(id);
        uow.ExchangeProposals.Remove(p);
        await uow.SaveChangesAsync();
        if (p.CvStoredName is not null) storage.Delete(p.CvStoredName);
    }

    public async Task<ExchangeProposalDto> AcceptAsync(long id, ExchangeDecisionRequest r)
    {
        var p = await LoadToDecideAsync(id, r);
        Decide(p, S.Accepted);
        PayoutRules.Approve(p, p.Amount, me.RequireUserId(), me.FullName, clock.UtcNow);
        var hasAccount = await bankAccounts.FindAsync(p.InstitutionId) is not null;
        await TellInstitutionAsync(p, "UGC accepted your exchange course", $"{p.Topic} by {p.LecturerName}, BDT {p.Amount:N0}. It can no longer be changed.{(hasAccount ? "" : " Add your institution's bank account, so that UGC can send the money.")}");
        await uow.SaveChangesAsync();
        return Dto(p);
    }

    public async Task<ExchangeProposalDto> RejectAsync(long id, ExchangeDecisionRequest r)
    {
        var p = await LoadToDecideAsync(id, r);
        p.RejectReason = Text(r.Reason, "why the course is rejected", ExchangeProposal.MaxNoteLength);
        Decide(p, S.Rejected);
        await TellInstitutionAsync(p, "UGC rejected your exchange course", $"{p.Topic}: {p.RejectReason}");
        await uow.SaveChangesAsync();
        return Dto(p);
    }

    public async Task<PayoutAccountDto> GetBankAccountAsync(long id)
    {
        await RequireCommissionAsync();
        var p = await uow.ExchangeProposals.GetByIdAsync(id) ?? throw new NotFoundException("Exchange course", id);
        return bankAccounts.ToDto(await bankAccounts.FindAsync(p.InstitutionId) ?? throw new NotFoundException(NoBankAccount));
    }

    public async Task<ExchangeProposalDto> PayAsync(long id, PaymentRequest payment)
    {
        await RequireCommissionAsync();
        var p = await uow.ExchangeProposals.GetWithInstitutionAsync(id) ?? throw new NotFoundException("Exchange course", id);
        if (p.Status == S.Paid) throw new ConflictException("This course is already paid.");
        if (p.Status != S.Accepted) throw new BadRequestException("This course is not accepted yet.");
        var account = await bankAccounts.FindAsync(p.InstitutionId) ?? throw new ConflictException(NoBankAccount);

        var (reference, proof) = await payouts.PrepareReceiptAsync(payment);
        try
        {
            PayoutRules.Apply(p, account, reference, proof);
            p.Status = S.Paid;
            p.PaidAt = clock.UtcNow;
            p.PaidByName = me.FullName;
            await TellInstitutionAsync(p, "UGC sent the money for your exchange course",
                $"BDT {p.Amount:N0} for {p.Topic} is sent to {p.PaidToMasked}, reference {reference}.");
            await uow.SaveChangesAsync();
        }
        catch
        {
            payouts.Discard(proof);
            throw;
        }
        return Dto(p);
    }

    public async Task<DocumentFile> OpenProofAsync(long id)
    {
        var p = await uow.ExchangeProposals.GetByIdAsync(id);
        return p is not null && await scope.CoversAsync(p.InstitutionId) ? payouts.OpenProof(p) : throw new NotFoundException("Exchange course", id);
    }

    public async Task<DocumentFile> OpenCvAsync(long id)
    {
        var p = await uow.ExchangeProposals.GetByIdAsync(id);
        if (p is null || !await scope.CoversAsync(p.InstitutionId)) throw new NotFoundException("Exchange course", id);
        var content = p.CvStoredName is null ? null : storage.OpenRead(p.CvStoredName);
        return new DocumentFile(content ?? throw new NotFoundException("The CV of this course is missing."), DocumentRules.ContentTypes[".pdf"], p.CvFileName ?? "cv.pdf");
    }

    // ---------- helpers ----------

    /// <summary>Checks the CV and puts it on the course. Call it after every other check; the caller deletes the file if saving the course fails.</summary>
    private async Task SaveCvAsync(ExchangeProposal p, IncomingFile? cv)
    {
        if (cv is null || cv.Length <= 0) throw new BadRequestException("Attach the lecturer's CV as PDF.");
        if (cv.Length > MaxCvBytes) throw new BadRequestException("The CV can be at most 5 MB.");
        var head = new byte[DocumentRules.SniffBytes];
        int read;
        await using (var s = cv.Open()) read = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        if (!string.Equals(Path.GetExtension(cv.FileName), ".pdf", StringComparison.OrdinalIgnoreCase) || DocumentRules.Sniff(".pdf", head.AsSpan(0, read)) is null)
            throw new BadRequestException("The CV must be a PDF file.");
        await using var content = cv.Open();
        p.CvStoredName = await storage.SaveAsync(content, ".pdf");
        p.CvFileName = DocumentRules.CleanFileName(cv.FileName);
    }

    private const string NoBankAccount = "This institution has not added its bank account yet.";

    /// <summary>An institution never decides on or pays its own course, even if its role is given the permission in the database.</summary>
    private async Task RequireCommissionAsync()
    {
        if (await scope.IdAsync() is not null) throw new ForbiddenException("Only the Commission can do this.");
    }

    /// <summary>The caller's own institution's course, still open to change. Another institution's is reported as missing.</summary>
    private async Task<ExchangeProposal> LoadUnlockedAsync(long id)
    {
        var mine = await scope.IdAsync() ?? throw new ForbiddenException("Only the institution can change its course.");
        var p = await uow.ExchangeProposals.GetWithInstitutionAsync(id);
        if (p is null || p.InstitutionId != mine) throw new NotFoundException("Exchange course", id);
        return p.Status is S.Accepted or S.Paid ? throw new BadRequestException("UGC accepted this course, so it is locked.") : p;
    }

    private async Task<ExchangeProposal> LoadToDecideAsync(long id, ExchangeDecisionRequest r)
    {
        await RequireCommissionAsync();
        var p = await uow.ExchangeProposals.GetWithInstitutionAsync(id) ?? throw new NotFoundException("Exchange course", id);
        if (p.Status != S.Submitted) throw new ConflictException("This course is already decided.");
        if (p.Revision != r.Revision) throw new ConflictException("The institution changed this course since you opened it. Load the page again and read it before deciding.");
        return p;
    }

    private void Decide(ExchangeProposal p, S status)
    {
        p.Status = status;
        p.DecidedAt = clock.UtcNow;
        p.DecidedByName = me.FullName;
    }

    private Task TellCommissionAsync(ExchangeProposal p, string institution) =>
        notify.NotifyHoldersAsync(P.ProposalDecide, null, "Exchange course to accept",
            $"{institution}: {p.Topic} by {p.LecturerName}, BDT {p.Amount:N0}.", Links.ExchangeProposal(p.Id));

    private Task TellInstitutionAsync(ExchangeProposal p, string title, string body) =>
        notify.NotifyHoldersAsync(P.ProposalManage, p.InstitutionId, title, body, Links.ExchangeProposal(p.Id));

    /// <summary>Checks the fields in the form's order, so the first message is about the first wrong field.</summary>
    private static ExchangeProposal Read(ExchangeProposalRequest r) => new()
    {
        LecturerName = Text(r.LecturerName, "the lecturer's name"),
        LecturerExpertise = Text(r.LecturerExpertise, "the lecturer's profession or expertise"),
        LecturerCountry = Text(r.LecturerCountry, "the lecturer's country"),
        IsDiaspora = r.IsDiaspora,
        Topic = Text(r.Topic, "the topic"),
        Purpose = Optional(r.Purpose, "why the course is needed", ExchangeProposal.MaxNoteLength),
        Outline = Optional(r.Outline, "the course outline", ExchangeProposal.MaxOutlineLength),
        Audience = Optional(r.Audience, "who the course is for", ExchangeProposal.MaxTextLength),
        StudentCount = r.StudentCount is null ? null : Whole(r.StudentCount, "the number of students", MaxStudents),
        Mode = string.IsNullOrWhiteSpace(r.Mode) ? null : Enum.TryParse<ExchangeCourseMode>(r.Mode, true, out var mode) && Enum.IsDefined(mode)
            ? mode : throw new BadRequestException("Choose how the classes are held: online, in person or both."),
        StartDate = r.StartDate,
        EndDate = r.EndDate < r.StartDate ? throw new BadRequestException("The end date cannot be before the start date.") : r.EndDate,
        ClassCount = Whole(r.ClassCount, "the number of classes", MaxClasses),
        HoursPerClass = r.HoursPerClass is { } h && h > 0 && h <= MaxHoursPerClass && h == Math.Round(h, 2)
            ? h : throw new BadRequestException($"Enter the hours per class: more than 0, at most {MaxHoursPerClass}, with up to 2 decimals."),
        Amount = Whole(r.Amount, "the amount in whole taka", MaxAmount),
        Note = Optional(r.Note, "the note", ExchangeProposal.MaxNoteLength),
    };

    private static string Text(string? value, string what, int max = ExchangeProposal.MaxTextLength)
    {
        // A multipart form sends each line break as two characters; the browser counted one.
        var text = value?.ReplaceLineEndings("\n").Trim();
        if (string.IsNullOrEmpty(text)) throw new BadRequestException($"Enter {what}.");
        return text.Length <= max ? text : throw new BadRequestException($"Enter {what} in at most {max} characters.");
    }

    private static string? Optional(string? value, string what, int max) => string.IsNullOrWhiteSpace(value) ? null : Text(value, what, max);

    private static int Whole(int? value, string what, int max) =>
        value is { } v && v > 0 && v <= max ? v : throw new BadRequestException($"Enter {what}: 1 to {max:N0}.");

    private static ExchangeProposalDto Dto(ExchangeProposal p) => new(
        p.Id, p.Institution.Name, p.LecturerName, p.LecturerExpertise, p.LecturerCountry, p.IsDiaspora,
        p.CvFileName, p.CvStoredName is null ? null : $"/exchange/proposals/{p.Id}/cv",
        p.Topic, p.Outline, p.Purpose, p.Audience, p.StudentCount, p.Mode?.ToString(), p.StartDate, p.EndDate,
        p.ClassCount, p.HoursPerClass, p.TotalHours, p.Amount, p.Note,
        p.Status.ToString(), p.Revision, p.SentAt, p.DecidedAt, p.DecidedByName, p.RejectReason,
        p.PaidAt, p.PaidByName, PayoutRules.Info(p, $"/exchange/proposals/{p.Id}/proof"));
}
