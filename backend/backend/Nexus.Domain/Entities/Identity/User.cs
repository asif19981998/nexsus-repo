using Microsoft.AspNetCore.Identity;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Entities.Identity;

/// <summary>ASP.NET Identity user. Each user holds exactly one role (Admin, Student, Mentor, Trainer, Monitor or Institution).</summary>
public class User : IdentityUser<long>
{
    public required string FullName { get; set; }

    /// <summary>Job title, shown for mentors ("Deputy Director, Research").</summary>
    public string? Designation { get; set; }

    /// <summary>Home department of a mentor.</summary>
    public long? DepartmentId { get; set; }
    public Department? Department { get; set; }

    /// <summary>
    /// Only on Institution accounts: the university or institution this person works for. They verify the academic
    /// documents of students whose main education line is at this institution.
    /// </summary>
    public long? InstitutionId { get; set; }
    public University? Institution { get; set; }

    /// <summary>What the person does. Admin accounts always have one, Institution accounts are always Head, the others have none.</summary>
    public Duty? Duty { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// A new Admin or Institution account that a second person has not approved yet; <see cref="CreatedById"/> asked for it.
    /// It has no password and stays inactive until then.
    /// </summary>
    public bool AwaitingApproval { get; set; }

    public DateTime CreatedAt { get; set; }
    public long? CreatedById { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public long? LastModifiedById { get; set; }

    public StudentProfile? StudentProfile { get; set; }

    /// <summary>Only on Trainer accounts: the university the teacher works at.</summary>
    public TrainerProfile? TrainerProfile { get; set; }

    /// <summary>Education history; see <see cref="Education"/>.</summary>
    public ICollection<Education> Educations { get; set; } = new List<Education>();

    /// <summary>The education line cl.7 reads, when the person has one. Needs <see cref="Educations"/> loaded.</summary>
    public Education? MainEducation() => Educations.FirstOrDefault(e => e.IsMain);

    public ICollection<IdentityUserRole<long>> UserRoles { get; set; } = new List<IdentityUserRole<long>>();
}
