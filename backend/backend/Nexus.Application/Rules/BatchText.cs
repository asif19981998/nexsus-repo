using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Entities.SoftSkills;

namespace Nexus.Application.Rules;

/// <summary>The longest texts a batch of either programme can hold, so a longer one is a clear message and not a database error.</summary>
public static class BatchText
{
    public static void Check(string? name, string? note)
    {
        Max(name, 100, "The batch name");
        Max(note, 1000, "The note");
    }

    public static void CheckVenue(string? venue) => Max(venue, SoftSkillUniversityGroup.MaxVenueLength, "The venue");

    private static void Max(string? value, int max, string field)
    {
        if (value?.Trim().Length > max) throw new BadRequestException($"{field} can have at most {max} characters.");
    }
}
