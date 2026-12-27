using Nexus.Application.Rules;
using Nexus.BuildingBlocks.Exceptions;

namespace Nexus.Application.Services.Institutions;

public interface IInstitutionBatchService
{
    /// <summary>Assigning students to the batches of one programme: "internship" or "softskill".</summary>
    InstitutionProgrammeBatches For(string module);
}

public sealed class InstitutionBatchService(
    InstitutionInternshipBatches internship, InstitutionSoftSkillBatches softSkill) : IInstitutionBatchService
{
    public InstitutionProgrammeBatches For(string module) => module switch
    {
        Modules.Internship => internship,
        Modules.SoftSkill => softSkill,
        _ => throw new NotFoundException("Programme", module),
    };
}
