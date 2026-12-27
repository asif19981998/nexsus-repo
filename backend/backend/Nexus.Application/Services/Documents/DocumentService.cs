using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Enums;

namespace Nexus.Application.Services.Documents;

public interface IDocumentService
{
    /// <summary>Document types a person can upload, in display order.</summary>
    Task<List<DocumentTypeDto>> ListTypesAsync();

    /// <summary>The signed-in user's library: the current version of each document.</summary>
    Task<List<MyDocumentDto>> ListMineAsync();

    /// <summary>Adds a document, or replaces the current one of the same type with a new version.</summary>
    Task<MyDocumentDto> UploadAsync(long documentTypeId, IncomingFile file);

    /// <summary>
    /// The signed-in Institution account adds a document for one of its own students. It is verified at once when the
    /// account may verify documents; otherwise it waits for the institution's account.
    /// </summary>
    Task<MyDocumentDto> UploadForStudentAsync(long studentId, long documentTypeId, IncomingFile file);

    Task DeleteMineAsync(long documentId);

    /// <summary>A document's file, for its owner or a reviewer.</summary>
    Task<DocumentFile> OpenFileAsync(long documentId);

    // ---------- review (administrator) ----------

    /// <summary>Another user's library, for a reviewer.</summary>
    Task<List<MyDocumentDto>> ListForUserAsync(long userId);

    /// <summary>Marks the document checked. An identity document also marks the person's identity verified.</summary>
    Task<MyDocumentDto> VerifyAsync(long documentId);

    /// <summary>Sends the document back with a reason; the person uploads a new file.</summary>
    Task<MyDocumentDto> RejectAsync(long documentId, string? note);

    // ---------- review (institution) ----------

    /// <summary>The signed-in Institution account's queue: its students' documents. Status: Submitted, Verified, Rejected or null for all.</summary>
    Task<InstitutionQueueDto> ListInstitutionQueueAsync(string? status);
}

/// <summary>
/// The document library. It belongs to the account, so the same files serve every module (internship, training, jobs).
/// Files go to private storage; only <see cref="OpenFileAsync"/> hands them out, after checking who asks.
/// </summary>
public sealed class DocumentService(
    IUnitOfWork uow, ICurrentUserService me, IPermissionService permissions, IDocumentStorage storage, 
    INotificationService notify, IClock clock, IInstitutionScope scope) : IDocumentService
{
    public async Task<List<DocumentTypeDto>> ListTypesAsync()
    {
        var types = await uow.DocumentTypes.FindAsync(t => t.IsActive);
        return types.OrderBy(t => t.Category).ThenBy(t => t.SortOrder).ThenBy(t => t.Name).Select(ToDto).ToList();
    }

    public async Task<List<MyDocumentDto>> ListMineAsync() =>
        (await uow.Documents.ListCurrentForUserAsync(me.RequireUserId())).Select(ToDto).ToList();

    public Task<MyDocumentDto> UploadAsync(long documentTypeId, IncomingFile file) => StoreAsync(me.RequireUserId(), documentTypeId, file, null);

    public async Task<MyDocumentDto> UploadForStudentAsync(long studentId, long documentTypeId, IncomingFile file)
    {
        await permissions.RequireAsync(Permissions.InstitutionStudentsManage);
        var institution = await uow.Users.GetInstitutionIdAsync(me.RequireUserId()) is { } iid ? await uow.Universities.GetByIdAsync(iid) : null;
        if (institution is not { IsActive: true }) throw new ForbiddenException("This account is not linked to an active institution.");
        if (!await uow.Users.IsStudentOfInstitutionAsync(studentId, institution.Id)) throw new NotFoundException("Student", studentId);
        return await StoreAsync(studentId, documentTypeId, file, institution);
    }

    /// <param name="supplier">The institution adding the file for its student; null when the owner uploads it.</param>
    private async Task<MyDocumentDto> StoreAsync(long userId, long documentTypeId, IncomingFile file, Domain.Entities.Setup.University? supplier)
    {
        var type = await uow.DocumentTypes.GetByIdAsync(documentTypeId);
        if (type is null || !type.IsActive || (supplier is not null && !type.ReviewedByInstitution)) throw new BadRequestException("Choose a document type.");

        var (extension, contentType) = await CheckFileAsync(type, file);
        var previous = await uow.Documents.GetCurrentTrackedAsync(userId, type.Id);

        string stored;
        await using (var content = file.Open()) stored = await storage.SaveAsync(content, extension);

        var verified = supplier is not null && await permissions.HasAsync(Permissions.InstitutionDocumentsReview);

        // A student's document goes to their university when it can review; otherwise to the Commission.
        var reviewerInstitutionId = supplier is not null ? supplier.Id : type.ReviewedByInstitution ? await uow.Documents.InstitutionReviewerForAsync(userId) : null;

        var doc = new UserDocument
        {
            UserId = userId,
            DocumentTypeId = type.Id,
            ReviewerInstitutionId = reviewerInstitutionId,
            Version = (previous?.Version ?? 0) + 1,
            FileName = DocumentRules.CleanFileName(file.FileName),
            StoredName = stored,
            ContentType = contentType,
            SizeBytes = file.Length,
        };
        if (verified) Review(doc, DocumentStatus.Verified, null);
        // A version an application was sent with stays (no longer current); any other old version goes.
        var keepPrevious = previous is not null && await uow.Documents.IsAttachedAsync(previous.Id);
        try
        {
            if (previous is not null)
            {
                if (keepPrevious) previous.IsCurrent = false;
                else uow.Documents.Remove(previous);
            }
            await uow.Documents.AddAsync(doc);
            if (supplier is not null && !verified)
                await notify.NotifyAsync(userId, $"{type.Name} added", $"{supplier.Name} added your {type.Name}. It waits for verification.", Links.MyDocuments);
            if (verified)
            {
                if (type.IsIdentity) await MarkIdentityVerifiedAsync(userId, type, doc.Version);
                await notify.NotifyAsync(userId, $"{type.Name} added", $"{supplier!.Name} added your {type.Name} and verified it.", Links.MyDocuments);
            }
            else if (reviewerInstitutionId is { } iid)
                foreach (var reviewer in await uow.Users.ListInstitutionReviewerIdsAsync(iid))
                    await notify.NotifyAsync(reviewer, $"{type.Name} to verify", $"{me.FullName} uploaded a {type.Name.ToLowerInvariant()} for verification.", Links.Verification);
            await uow.SaveChangesAsync();
        }
        catch
        {
            storage.Delete(stored);
            throw;
        }
        if (previous is not null && !keepPrevious) storage.Delete(previous.StoredName);

        doc.DocumentType = type;
        if (reviewerInstitutionId is { } rid) doc.ReviewerInstitution = await uow.Universities.GetByIdAsync(rid);
        return ToDto(doc);
    }

    public async Task DeleteMineAsync(long documentId)
    {
        var userId = me.RequireUserId();
        var doc = await uow.Documents.GetByIdAsync(documentId);
        if (doc is null || doc.UserId != userId || !doc.IsCurrent) throw new NotFoundException("Document", documentId);
        if (await uow.Documents.IsAttachedToLiveApplicationAsync(doc.Id, InternshipRules.LiveStatuses))
            throw new ConflictException("Your application in progress uses this document, so it cannot be deleted. Upload a new version instead.");

        // An application from the past still points at it: hide it from the library but keep the file.
        var keep = await uow.Documents.IsAttachedAsync(doc.Id);
        if (keep) doc.IsCurrent = false;
        else uow.Documents.Remove(doc);
        await uow.SaveChangesAsync();
        if (!keep) storage.Delete(doc.StoredName);
    }

    public async Task<DocumentFile> OpenFileAsync(long documentId)
    {
        var userId = me.RequireUserId();
        var doc = await uow.Documents.GetByIdAsync(documentId);
        // Someone else's document looks the same as a missing one. Who may view users sees every document.
        if (doc is null || (doc.UserId != userId && !await permissions.HasAsync(Permissions.UsersView)
                && !await IsSentToMeAsync(doc) && !await IsMyInstitutionsAsync(doc) && !await IsMyStudentsAsync(doc)))
            throw new NotFoundException("Document", documentId);
        var content = storage.OpenRead(doc.StoredName) ?? throw new NotFoundException("The file of this document is missing.");
        return new DocumentFile(content, doc.ContentType, doc.FileName);
    }

    // ---------- review (administrator) ----------

    public async Task<List<MyDocumentDto>> ListForUserAsync(long userId)
    {
        await permissions.RequireAsync(Permissions.UsersView);
        if (await uow.Users.GetAsync(userId) is null) throw new NotFoundException("User", userId);
        return (await uow.Documents.ListCurrentForUserAsync(userId)).Select(ToDto).ToList();
    }

    public async Task<MyDocumentDto> VerifyAsync(long documentId)
    {
        var (doc, type, institution) = await ForReviewAsync(documentId);
        Review(doc, DocumentStatus.Verified, null);

        var identityNow = type.IsIdentity && await MarkIdentityVerifiedAsync(doc.UserId, type, doc.Version);

        await notify.NotifyAsync(doc.UserId,
            identityNow ? "Your identity is verified" : $"{type.Name} verified",
            identityNow ? $"Your {type.Name} was checked. Every programme now accepts your identity."
                : institution is null ? $"The administrator checked your {type.Name}." : $"{institution.Name} verified your {type.Name}.",
            Links.MyDocuments);
        await uow.SaveChangesAsync();
        doc.DocumentType = type;
        doc.ReviewerInstitution = institution;
        return ToDto(doc);
    }

    public async Task<MyDocumentDto> RejectAsync(long documentId, string? note)
    {
        var reason = note?.Trim();
        if (string.IsNullOrEmpty(reason)) throw new BadRequestException("Write what is wrong, so the person knows what to upload.");
        if (reason.Length > UserDocument.MaxReviewNoteLength)
            throw new BadRequestException($"The note can be at most {UserDocument.MaxReviewNoteLength} characters.");

        var (doc, type, institution) = await ForReviewAsync(documentId);
        var wasVerified = doc.Status == DocumentStatus.Verified;
        Review(doc, DocumentStatus.Rejected, reason);
        if (type.IsIdentity && wasVerified) await WithdrawIdentityAsync(doc);
        await notify.NotifyAsync(doc.UserId, $"{type.Name} needs a new file",
            institution is null ? reason : $"{institution.Name}: {reason}", Links.MyDocuments, email: true);
        await uow.SaveChangesAsync();
        doc.DocumentType = type;
        doc.ReviewerInstitution = institution;
        return ToDto(doc);
    }

    /// <summary>
    /// The tracked document, its type and its reviewing institution, after checking the caller may review it. A file
    /// routed to an institution is reviewed by that institution's accounts. The Commission may review any file; doing so
    /// on a routed one takes the file over, so it no longer names the institution as its reviewer.
    /// </summary>
    private async Task<(UserDocument Doc, DocumentType Type, Domain.Entities.Setup.University? Institution)> ForReviewAsync(long documentId)
    {
        var doc = await uow.Documents.GetByIdAsync(documentId);
        if (doc is null) throw new NotFoundException("Document", documentId);
        var institution = doc.ReviewerInstitutionId is { } iid ? await uow.Universities.GetByIdAsync(iid) : null;
        Domain.Entities.Setup.University? takenFrom = null;
        if (institution is null)
        {
            await permissions.RequireAsync(Permissions.DocumentsReview);
        }
        else if (!await IsMyInstitutionsAsync(doc))
        {
            // Someone who may not review it learns nothing about it.
            if (!await permissions.HasAsync(Permissions.DocumentsReview)) throw new NotFoundException("Document", documentId);
            takenFrom = institution;
        }
        if (doc.UserId == me.RequireUserId()) throw new BadRequestException("You cannot review your own document.");
        if (!doc.IsCurrent) throw new ConflictException("A newer version of this document was uploaded. Review that one.");
        var type = await uow.DocumentTypes.GetByIdAsync(doc.DocumentTypeId) ?? throw new NotFoundException("DocumentType", doc.DocumentTypeId);
        if (takenFrom is not null)
        {
            doc.ReviewerInstitutionId = null;
            return (doc, type, null);
        }
        return (doc, type, institution);
    }

    /// <summary>One verified identity document proves who the person is, for every programme. True when this one did it.</summary>
    private async Task<bool> MarkIdentityVerifiedAsync(long userId, DocumentType type, int version)
    {
        var user = await uow.Users.GetTrackedWithProfileAsync(userId);
        if (user?.StudentProfile is not { IdentityVerified: false } profile) return false;
        profile.IdentityVerified = true;
        return true;
    }

    /// <summary>A verified identity document was rejected: the identity stands only if another verified one supports it.</summary>
    private async Task WithdrawIdentityAsync(UserDocument rejected)
    {
        var others = await uow.Documents.ListCurrentForUserAsync(rejected.UserId);
        if (others.Any(d => d.Id != rejected.Id && d.DocumentType.IsIdentity && d.Status == DocumentStatus.Verified)) return;
        var user = await uow.Users.GetTrackedWithProfileAsync(rejected.UserId);
        if (user?.StudentProfile is not { IdentityVerified: true } profile) return;
        profile.IdentityVerified = false;
    }

    /// <summary>
    /// True for a version sent with an application the caller may open: of a programme they work on and, for an institution,
    /// to its own batches.
    /// </summary>
    private async Task<bool> IsSentToMeAsync(UserDocument doc)
    {
        var modules = new List<string>();
        if (await permissions.HasAsync(Permissions.ApplicationView)) modules.Add(Modules.Internship);
        if (await permissions.HasAsync(Permissions.SoftSkill.ApplicationView)) modules.Add(Modules.SoftSkill);
        if (await permissions.HasAsync(Permissions.SoftSkill.TrainerReview)) modules.Add(Modules.SoftSkillTrainer);
        return modules.Count > 0 && await uow.Documents.IsAttachedToAsync(doc.Id, modules, await scope.IdAsync());
    }

    /// <summary>True when the file is routed to the caller's institution and the caller may review for it.</summary>
    private async Task<bool> IsMyInstitutionsAsync(UserDocument doc)
    {
        if (doc.ReviewerInstitutionId is not { } iid || me.UserId is not { } userId) return false;
        if (!await permissions.HasAsync(Permissions.InstitutionDocumentsReview)) return false;
        return await uow.Users.GetInstitutionIdAsync(userId) == iid;
    }

    /// <summary>True for a current file of a student of the caller's institution, whoever verified it.</summary>
    private async Task<bool> IsMyStudentsAsync(UserDocument doc)
    {
        if (!doc.IsCurrent || me.UserId is not { } userId) return false;
        if (!await permissions.HasAsync(Permissions.InstitutionDocumentsReview) && !await permissions.HasAsync(Permissions.InstitutionStudentsManage)) return false;
        return await uow.Users.GetInstitutionIdAsync(userId) is { } iid && await uow.Users.IsStudentOfInstitutionAsync(doc.UserId, iid);
    }

    // ---------- review (institution) ----------

    public async Task<InstitutionQueueDto> ListInstitutionQueueAsync(string? status)
    {
        await permissions.RequireAsync(Permissions.InstitutionDocumentsReview);
        var institutionId = await uow.Users.GetInstitutionIdAsync(me.RequireUserId())
            ?? throw new ForbiddenException("This account is not linked to an institution. Ask the Commission to set it.");
        var institution = await uow.Universities.GetByIdAsync(institutionId) ?? throw new NotFoundException("Institution", institutionId);

        DocumentStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            if (!Enum.TryParse<DocumentStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                throw new BadRequestException("Status must be Submitted, Verified, Rejected or all.");
            filter = parsed;
        }

        var docs = await uow.Documents.ListForInstitutionAsync(institutionId, filter);
        var waiting = (await uow.Documents.CountWaitingByInstitutionAsync()).GetValueOrDefault(institutionId);
        return new InstitutionQueueDto(institution.Id, institution.Name, waiting, docs.Select(d =>
        {
            var main = d.User.MainEducation();
            return new InstitutionDocumentDto(
                d.Id, d.UserId, d.User.FullName, d.User.Email!, d.User.PhoneNumber,
                main?.Programme, main?.Level.ToString(), main?.Status.ToString(), main?.CurrentYear,
                main?.ResultMonth?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                d.DocumentType.Code, d.DocumentType.Name, d.Version, d.FileName, d.ContentType, d.SizeBytes,
                d.Status.ToString(), d.ReviewNote, d.CreatedAt, d.ReviewedAt, d.ReviewedByName);
        }).ToList());
    }

    private void Review(UserDocument doc, DocumentStatus status, string? note)
    {
        doc.Status = status;
        doc.ReviewNote = note;
        doc.ReviewedAt = clock.UtcNow;
        doc.ReviewedById = me.UserId;
        doc.ReviewedByName = me.FullName;
    }

    // ---------- helpers ----------

    private static async Task<(string Extension, string ContentType)> CheckFileAsync(DocumentType type, IncomingFile f)
    {
        var allowed = DocumentRules.ExtensionsOf(type);
        var formats = DocumentRules.Describe(allowed);
        if (f.Length <= 0) throw new BadRequestException("The file is empty.");
        if (f.Length > type.MaxBytes) throw new BadRequestException($"{type.Name} can be at most {Megabytes(type.MaxBytes)}.");

        var extension = Path.GetExtension(f.FileName ?? "").ToLowerInvariant();
        if (!allowed.Contains(extension)) throw new BadRequestException($"Upload {type.Name} as {formats}.");

        var head = new byte[DocumentRules.SniffBytes];
        int read;
        await using (var s = f.Open()) read = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        var contentType = DocumentRules.Sniff(extension, head.AsSpan(0, read))
            ?? throw new BadRequestException($"The file is not a real {extension.TrimStart('.').ToUpperInvariant()}. Upload {type.Name} as {formats}.");
        return (extension, contentType);
    }

    private static string Megabytes(long bytes) => $"{bytes / (1024.0 * 1024):0.#} MB";

    private static DocumentTypeDto ToDto(DocumentType t) =>
        new(t.Id, t.Code, t.Name, t.Description, t.Category.ToString(), t.IsIdentity, DocumentRules.ExtensionsOf(t), t.MaxBytes, t.ReviewedByInstitution);

    internal static MyDocumentDto ToDto(UserDocument d) =>
        new(d.Id, d.DocumentTypeId, d.DocumentType.Code, d.DocumentType.Name, d.DocumentType.Category.ToString(), d.Version,
            d.FileName, d.ContentType, d.SizeBytes, d.Status.ToString(), d.ReviewNote, d.CreatedAt, d.ReviewedAt, d.ReviewedByName,
            d.DocumentType.ReviewedByInstitution, d.ReviewerInstitution?.Name);
}
