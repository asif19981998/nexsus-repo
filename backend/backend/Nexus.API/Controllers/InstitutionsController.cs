using Microsoft.AspNetCore.Mvc;
using Nexus.API.Security;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Institutions;
using Nexus.Application.Dtos.Internships;
using Nexus.Application.Dtos.SoftSkills;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Documents;
using Nexus.Application.Services.Institutions;
using Nexus.Application.Services.Internships;
using Nexus.Application.Services.SoftSkills;

namespace Nexus.API.Controllers;

/// <summary>The Commission registers institutions, each with one account.</summary>
[ApiController]
[Route("api/v1/institutions")]
[HasPermission(Permissions.InstitutionsManage)]
public class InstitutionsController(IInstitutionService institutions) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<InstitutionListItemDto>>> List([FromQuery] string? search) => Ok(await institutions.ListAsync(search));

    [HttpGet("{id:long}")]
    public async Task<ActionResult<InstitutionDetailDto>> Get(long id) => Ok(await institutions.GetAsync(id));

    /// <summary>A new institution with its account, which waits for a second person: see account-requests.</summary>
    [HttpPost]
    public async Task<ActionResult<InstitutionDetailDto>> Create(CreateInstitutionRequest request)
    {
        var created = await institutions.CreateAsync(request);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<InstitutionDetailDto>> Update(long id, InstitutionRequest request) => Ok(await institutions.UpdateAsync(id, request));

    [HttpPost("{id:long}/active")]
    public async Task<ActionResult<InstitutionDetailDto>> SetActive(long id, SetInstitutionActiveRequest request) =>
        Ok(await institutions.SetActiveAsync(id, request.IsActive));

    /// <summary>A new account for an institution that has none.</summary>
    [HttpPost("{id:long}/accounts")]
    public async Task<ActionResult<InstitutionDetailDto>> AddAccount(long id, InstitutionAccountRequest request) =>
        Ok(await institutions.AddAccountAsync(id, request));
}

/// <summary>An institution account's own queue. Verify and reject use the shared document endpoints.</summary>
[ApiController]
[Route("api/v1/institution")]
public class InstitutionReviewController(IDocumentService documents) : ControllerBase
{
    /// <summary>Its students' documents. status: Submitted (default view), Verified, Rejected or all.</summary>
    [HttpGet("documents")]
    [HasPermission(Permissions.InstitutionDocumentsReview)]
    public async Task<ActionResult<InstitutionQueueDto>> Documents([FromQuery] string? status) => Ok(await documents.ListInstitutionQueueAsync(status));
}

/// <summary>An institution account adds its own students and keeps their education and documents. Every call is limited to its own students.</summary>
[ApiController]
[Route("api/v1/institution/students")]
[HasPermission(Permissions.InstitutionStudentsManage)]
public class InstitutionStudentsController(IInstitutionStudentService students) : ControllerBase
{
    private const long MaxRequestBytes = DocumentRules.MaxBytesCap + 1024 * 1024;

    [HttpGet]
    public async Task<ActionResult<InstitutionStudentListDto>> List([FromQuery] string? search) => Ok(await students.ListAsync(search));

    [HttpGet("{id:long}")]
    public async Task<ActionResult<InstitutionStudentDto>> Get(long id) => Ok(await students.GetAsync(id));

    /// <summary>A new student account with its main education at this institution; the student gets the sign-in details by email.</summary>
    [HttpPost]
    public async Task<ActionResult<InstitutionStudentDto>> Create(CreateInstitutionStudentRequest request)
    {
        var created = await students.CreateAsync(request);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("{id:long}/educations")]
    public async Task<ActionResult<InstitutionStudentDto>> AddEducation(long id, EducationRequest request) => Ok(await students.AddEducationAsync(id, request));

    [HttpPut("{id:long}/educations/{educationId:long}")]
    public async Task<ActionResult<InstitutionStudentDto>> UpdateEducation(long id, long educationId, EducationRequest request) =>
        Ok(await students.UpdateEducationAsync(id, educationId, request));

    [HttpDelete("{id:long}/educations/{educationId:long}")]
    public async Task<ActionResult<InstitutionStudentDto>> DeleteEducation(long id, long educationId) => Ok(await students.DeleteEducationAsync(id, educationId));

    /// <summary>multipart/form-data: <c>documentTypeId</c> and <c>file</c>. Verified at once when the account may verify documents, otherwise it waits.</summary>
    [HttpPost("{id:long}/documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<ActionResult<InstitutionStudentDto>> Upload(long id, [FromForm] long documentTypeId, IFormFile? file)
    {
        if (file is null) return Problem(title: "BadRequestException", detail: "Choose a file to upload.", statusCode: StatusCodes.Status400BadRequest);
        return Ok(await students.UploadDocumentAsync(id, documentTypeId, new IncomingFile(file.FileName, file.Length, file.OpenReadStream)));
    }
}

/// <summary>
/// An institution account does for one of its own students what the student can do in the programmes. Same calls and rules as
/// internship/me and softskill/me; a student of another institution is 404. Signing in is not here: the institution gives
/// attendance for a day with attendance/admin/day.
/// </summary>
[ApiController]
[Route("api/v1/institution/students/{studentId:long}")]
[HasPermission(Permissions.InstitutionStudentsAct)]
public class InstitutionStudentActionsController(
    IStudentInternshipService internship, IStudentSoftSkillService softSkill, IStudentActorResolver actors, IRequirementService requirements) : ControllerBase
{
    /// <summary>For each programme: the documents the student has, and what is still missing.</summary>
    [HttpGet("requirements")]
    public async Task<ActionResult<List<ModuleChecklistDto>>> Requirements(long studentId)
    {
        var student = await actors.ForAsync(studentId);
        return Ok(new List<ModuleChecklistDto>
        {
            await requirements.GetChecklistAsync(Modules.Internship, student.Id), await requirements.GetChecklistAsync(Modules.SoftSkill, student.Id),
        });
    }

    [HttpGet("internship/eligibility")]
    public async Task<ActionResult<EligibilityDto>> InternshipEligibility(long studentId) => Ok(await internship.GetEligibilityAsync(studentId));

    [HttpGet("internship/open-batches")]
    public async Task<ActionResult<List<BatchDto>>> InternshipBatches(long studentId) => Ok(await internship.ListOpenBatchesAsync(studentId));

    /// <summary>The latest application with its internship, or 204 when the student has none.</summary>
    [HttpGet("internship/application")]
    public async Task<IActionResult> InternshipApplication(long studentId) =>
        await internship.GetMyApplicationAsync(studentId) is { } app ? Ok(app) : NoContent();

    [HttpPost("internship/apply")]
    public async Task<ActionResult<ApplicationDetailDto>> InternshipApply(long studentId, ApplyRequest request) => Ok(await internship.ApplyAsync(request, studentId));

    [HttpPost("internship/withdraw")]
    public async Task<ActionResult<ApplicationDetailDto>> InternshipWithdraw(long studentId) => Ok(await internship.WithdrawAsync(studentId));

    [HttpPost("internship/leave")]
    public async Task<ActionResult<ApplicationDetailDto>> InternshipLeave(long studentId, LeaveRequestBody request) =>
        Ok(await internship.RequestLeaveAsync(request, studentId));

    [HttpPost("internship/bills/{month:regex(^\\d{{4}}-\\d{{2}}$)}/submit")]
    public async Task<ActionResult<ApplicationDetailDto>> InternshipMonthlyReport(long studentId, string month, SubmitMonthlyReportRequest request) =>
        Ok(await internship.SubmitBillAsync(month, request, studentId));

    [HttpPost("internship/report")]
    public async Task<ActionResult<ApplicationDetailDto>> InternshipReport(long studentId, SubmitReportRequest request) =>
        Ok(await internship.SubmitReportAsync(request, studentId));

    [HttpGet("softskill/eligibility")]
    public async Task<ActionResult<SoftSkillEligibilityDto>> SoftSkillEligibility(long studentId) => Ok(await softSkill.GetEligibilityAsync(studentId));

    [HttpGet("softskill/open-batches")]
    public async Task<ActionResult<List<OpenBatchDto>>> SoftSkillBatches(long studentId) => Ok(await softSkill.ListOpenBatchesAsync(studentId));

    /// <summary>The latest application with the training, or 204 when the student has none.</summary>
    [HttpGet("softskill")]
    public async Task<IActionResult> SoftSkillMine(long studentId) => await softSkill.GetMineAsync(studentId) is { } mine ? Ok(mine) : NoContent();

    [HttpPost("softskill/apply")]
    public async Task<ActionResult<MySoftSkillDto>> SoftSkillApply(long studentId, SoftSkillApplyRequest request) => Ok(await softSkill.ApplyAsync(request, studentId));

    [HttpPost("softskill/withdraw")]
    public async Task<ActionResult<MySoftSkillDto>> SoftSkillWithdraw(long studentId) => Ok(await softSkill.WithdrawAsync(studentId));

    [HttpPost("softskill/leave")]
    public async Task<ActionResult<MySoftSkillDto>> SoftSkillLeave(long studentId, SoftSkillLeaveRequest request) =>
        Ok(await softSkill.RequestLeaveAsync(request, studentId));

    [HttpPost("softskill/report")]
    public async Task<ActionResult<MySoftSkillDto>> SoftSkillReport(long studentId, LearningReportRequest request) =>
        Ok(await softSkill.SubmitReportAsync(request, studentId));
}

/// <summary>
/// An institution account assigns its own students to a batch it opened. The batch itself is made and run through the
/// programme's endpoints (internship/… and softskill/…). The module in the path is "internship" or "softskill".
/// </summary>
[ApiController]
[Route("api/v1/institution/batches/{module}/{id:long}")]
[HasPermission(Permissions.InstitutionBatchesManage)]
public class InstitutionBatchesController(IInstitutionBatchService batches) : ControllerBase
{
    /// <summary>The institution's students outside the batch, with what keeps each one from being assigned to this programme.</summary>
    [HttpGet("candidates")]
    public async Task<ActionResult<InstitutionBatchCandidatesDto>> Candidates(string module, long id, [FromQuery] string? search) =>
        Ok(await batches.For(module).ListCandidatesAsync(id, search));

    /// <summary>All or none: 400 with code "not_assignable" and one line per student who cannot be assigned.</summary>
    [HttpPost("students")]
    public async Task<IActionResult> Assign(string module, long id, AssignStudentsRequest request)
    {
        await batches.For(module).AssignAsync(id, request);
        return NoContent();
    }

    [HttpDelete("students/{studentId:long}")]
    public async Task<IActionResult> RemoveStudent(string module, long id, long studentId)
    {
        await batches.For(module).RemoveStudentAsync(id, studentId);
        return NoContent();
    }
}
