using Nexus.Application.Common;
using Nexus.Application.Data;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.BuildingBlocks.Exceptions;

namespace Nexus.Application.Services.Institutions;

/// <summary>The student a self-service call is about, and the institution making it for them (null when the student does it).</summary>
public sealed record StudentActor(long Id, string Name, string? Institution)
{
    /// <summary>The text as written when the student acts, or with the institution named after it when that acts.</summary>
    public string Note(string text) => Institution is null ? text : $"{text} (by {Institution} for the student)";
}

public interface IStudentActorResolver
{
    /// <param name="studentId">Null: the signed-in student. Otherwise a student of the caller's institution; anyone else's looks like a missing one.</param>
    Task<StudentActor> ForAsync(long? studentId);

    /// <summary>Tells the student what their institution did for them. Nothing when the student acted.</summary>
    Task TellStudentAsync(StudentActor actor, string what, string link);
}

public sealed class StudentActorResolver(IUnitOfWork uow, ICurrentUserService me, INotificationService notify) : IStudentActorResolver
{
    public async Task<StudentActor> ForAsync(long? studentId)
    {
        if (studentId is not { } id) return new StudentActor(me.RequireUserId(), me.FullName ?? "", null);
        var institution = await InstitutionStudentService.InstitutionOfAsync(uow, me);
        if (!await uow.Users.IsStudentOfInstitutionAsync(id, institution.Id)) throw new NotFoundException("Student", id);
        var student = await uow.Users.GetAsync(id) ?? throw new NotFoundException("Student", id);
        return new StudentActor(id, student.User.FullName, institution.Name);
    }

    public async Task TellStudentAsync(StudentActor actor, string what, string link)
    {
        if (actor.Institution is not null) await notify.NotifyAsync(actor.Id, "Your institution acted for you", $"{actor.Institution} {what}", link);
    }
}
