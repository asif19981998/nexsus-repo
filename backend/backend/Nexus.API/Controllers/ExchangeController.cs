using Microsoft.AspNetCore.Mvc;
using Nexus.API.Security;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Exchange;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Services.Exchange;
using P = Nexus.Application.Security.Permissions.Exchange;

namespace Nexus.API.Controllers;

/// <summary>
/// National and Diaspora Exchange Program: institutions send courses by outside lecturers, the Commission accepts and pays them.
/// An institution account reaches only its own institution's courses.
/// </summary>
[ApiController]
[Route("api/v1/exchange/proposals")]
public class ExchangeController(IExchangeProposalService proposals, IInstitutionBankAccountService bankAccounts) : ControllerBase
{
    /// <summary>The largest CV plus room for the form fields.</summary>
    private const long MaxCourseBytes = ExchangeProposalService.MaxCvBytes + 1024 * 1024;

    [HttpGet]
    [HasPermission(P.ProposalView)]
    public async Task<ActionResult<List<ExchangeProposalDto>>> List() => Ok(await proposals.ListAsync());

    /// <summary>Multipart: the course's fields and <c>cv</c>, the lecturer's CV as PDF.</summary>
    [HttpPost]
    [HasPermission(P.ProposalManage)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxCourseBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxCourseBytes)]
    public async Task<ActionResult<ExchangeProposalDto>> Send([FromForm] ExchangeProposalRequest request, IFormFile? cv) =>
        Ok(await proposals.SendAsync(request, Incoming(cv)));

    /// <summary>The same form. Without a <c>cv</c> the course keeps the one it has.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(P.ProposalManage)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxCourseBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxCourseBytes)]
    public async Task<ActionResult<ExchangeProposalDto>> Update(long id, [FromForm] ExchangeProposalRequest request, IFormFile? cv) =>
        Ok(await proposals.UpdateAsync(id, request, Incoming(cv)));

    [HttpDelete("{id:long}")]
    [HasPermission(P.ProposalManage)]
    public async Task<IActionResult> Delete(long id)
    {
        await proposals.DeleteAsync(id);
        return NoContent();
    }

    [HttpPost("{id:long}/accept")]
    [HasPermission(P.ProposalDecide)]
    public async Task<ActionResult<ExchangeProposalDto>> Accept(long id, ExchangeDecisionRequest request) => Ok(await proposals.AcceptAsync(id, request));

    [HttpPost("{id:long}/reject")]
    [HasPermission(P.ProposalDecide)]
    public async Task<ActionResult<ExchangeProposalDto>> Reject(long id, ExchangeDecisionRequest request) => Ok(await proposals.RejectAsync(id, request));

    [HttpGet("{id:long}/bank-account")]
    [HasPermission(P.ProposalDecide)]
    public async Task<ActionResult<PayoutAccountDto>> BankAccount(long id) => Ok(await proposals.GetBankAccountAsync(id));

    /// <summary>Multipart: <c>transactionRef</c> and an optional <c>proof</c> receipt.</summary>
    [HttpPost("{id:long}/pay")]
    [HasPermission(P.ProposalDecide)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PaymentForm.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PaymentForm.MaxRequestBytes)]
    public async Task<ActionResult<ExchangeProposalDto>> Pay(long id, [FromForm] string? transactionRef, IFormFile? proof) =>
        Ok(await proposals.PayAsync(id, PaymentForm.From(transactionRef, proof)));

    [HttpGet("{id:long}/proof")]
    [HasPermission(P.ProposalView)]
    public async Task<IActionResult> Proof(long id) => Send(await proposals.OpenProofAsync(id));

    [HttpGet("{id:long}/cv")]
    [HasPermission(P.ProposalView)]
    public async Task<IActionResult> Cv(long id) => Send(await proposals.OpenCvAsync(id));

    private static IncomingFile? Incoming(IFormFile? f) => f is null ? null : new(f.FileName, f.Length, f.OpenReadStream);

    private FileStreamResult Send(DocumentFile file)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>The caller's own institution's bank account.</summary>
    [HttpGet("/api/v1/exchange/bank-account")]
    [HasPermission(P.ProposalManage, P.BankAccountManage)]
    public async Task<ActionResult<MyPayoutDto>> MyBankAccount() => Ok(await bankAccounts.GetMineAsync());

    [HttpPut("/api/v1/exchange/bank-account")]
    [HasPermission(P.BankAccountManage)]
    public async Task<ActionResult<MyPayoutDto>> SaveMyBankAccount(PayoutAccountRequest request) => Ok(await bankAccounts.SaveMineAsync(request));
}
