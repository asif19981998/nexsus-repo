using Microsoft.AspNetCore.Mvc;
using Nexus.API.Security;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Institutions;
using Nexus.Application.Security;
using Nexus.Application.Services.Documents;
using Nexus.Application.Services.Institutions;

namespace Nexus.API.Controllers;

/// <summary>The Commission registers institutions and their accounts.</summary>
[ApiController]
[Route("api/v1/institutions")]
[HasPermission(Permissions.InstitutionsManage)]
public class InstitutionsController(IInstitutionService institutions) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<InstitutionListItemDto>>> List([FromQuery] string? search) => Ok(await institutions.ListAsync(search));

    [HttpGet("{id:long}")]
    public async Task<ActionResult<InstitutionDetailDto>> Get(long id) => Ok(await institutions.GetAsync(id));

    /// <summary>A new institution with its primary account; the account gets its sign-in details by email.</summary>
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

    [HttpPost("{id:long}/accounts")]
    public async Task<ActionResult<InstitutionDetailDto>> AddAccount(long id, InstitutionAccountRequest request) =>
        Ok(await institutions.AddAccountAsync(id, request));
}

/// <summary>An institution account's own queue. Verify and reject use the shared document endpoints.</summary>
[ApiController]
[Route("api/v1/institution")]
public class InstitutionReviewController(IDocumentService documents) : ControllerBase
{
    /// <summary>Its students' university documents. status: Submitted (default view), Verified, Rejected or all.</summary>
    [HttpGet("documents")]
    [HasPermission(Permissions.InstitutionDocumentsReview)]
    public async Task<ActionResult<InstitutionQueueDto>> Documents([FromQuery] string? status) => Ok(await documents.ListInstitutionQueueAsync(status));
}
