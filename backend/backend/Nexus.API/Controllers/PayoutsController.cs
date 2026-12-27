using Microsoft.AspNetCore.Mvc;
using Nexus.API.Security;
using Nexus.Application.Dtos.Documents;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Users;
using P = Nexus.Application.Security.Permissions.SoftSkill;

namespace Nexus.API.Controllers;

/// <summary>
/// Where people are paid, and the receipts of payments. The "me" endpoints need only a signed-in user and touch only
/// that user's own account. Receipts go to the payee and to whoever may see that kind of payment.
/// </summary>
[ApiController]
public class PayoutsController(IPayoutService payouts) : ControllerBase
{
    [HttpGet("api/v1/me/payout-account")]
    public async Task<ActionResult<MyPayoutDto>> Mine() => Ok(await payouts.GetMineAsync());

    [HttpPut("api/v1/me/payout-account")]
    public async Task<ActionResult<MyPayoutDto>> SaveMine(PayoutAccountRequest request) => Ok(await payouts.SaveMineAsync(request));

    /// <summary>A payee's account in full, shown before approving or paying.</summary>
    [HttpGet("api/v1/payout-accounts/{userId:long}")]
    [HasPermission(Permissions.BillPay, P.StipendPay, P.HonorariumPay, Permissions.BillApprove, P.StipendApprove, P.HonorariumApprove)]
    public async Task<ActionResult<PayoutAccountDto>> ForPayee(long userId) => Ok(await payouts.GetForPayeeAsync(userId));

    [HttpGet("api/v1/payments/bill/{applicationId:long}/{month:regex(^\\d{{4}}-\\d{{2}}$)}/proof")]
    public async Task<IActionResult> BillProof(long applicationId, string month) => Send(await payouts.OpenBillProofAsync(applicationId, month));

    [HttpGet("api/v1/payments/stipend/{traineeId:long}/{no:int}/proof")]
    public async Task<IActionResult> StipendProof(long traineeId, int no) => Send(await payouts.OpenStipendProofAsync(traineeId, no));

    [HttpGet("api/v1/payments/honorarium/{kind}/{sourceId:long}/proof")]
    public async Task<IActionResult> HonorariumProof(string kind, long sourceId) => Send(await payouts.OpenHonorariumProofAsync(kind, sourceId));

    private FileStreamResult Send(DocumentFile file)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType, file.FileName);
    }
}

/// <summary>The multipart form every Pay endpoint takes: <c>transactionRef</c> and an optional <c>proof</c> file.</summary>
public static class PaymentForm
{
    /// <summary>The largest receipt plus room for the form fields.</summary>
    public const long MaxRequestBytes = PayoutRules.MaxProofBytes + 1024 * 1024;

    public static PaymentRequest From(string? transactionRef, IFormFile? proof) =>
        new(transactionRef, proof is null ? null : new IncomingFile(proof.FileName, proof.Length, proof.OpenReadStream));
}
