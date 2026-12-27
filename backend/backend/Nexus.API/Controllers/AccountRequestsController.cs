using Microsoft.AspNetCore.Mvc;
using Nexus.API.Security;
using Nexus.Application.Dtos.Users;
using Nexus.Application.Security;
using Nexus.Application.Services.Users;

namespace Nexus.API.Controllers;

/// <summary>
/// New Admin and Institution accounts waiting for a second person. The Commission's heads decide on them; whoever asked for one cannot approve it.
/// </summary>
[ApiController]
[Route("api/v1/account-requests")]
[HasPermission(Permissions.UsersManage)]
public class AccountRequestsController(IAccountRequestService requests) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<AccountRequestDto>>> List() => Ok(await requests.ListAsync());

    /// <summary>The account can be used from now on; its owner gets a link by email to choose the password.</summary>
    [HttpPost("{userId:long}/approve")]
    public async Task<ActionResult<ApprovedAccountDto>> Approve(long userId) => Ok(await requests.ApproveAsync(userId));

    /// <summary>Removes the account. A reason is needed, except from the person who asked for it.</summary>
    [HttpPost("{userId:long}/reject")]
    public async Task<IActionResult> Reject(long userId, RejectAccountRequest request)
    {
        await requests.RejectAsync(userId, request.Reason);
        return NoContent();
    }
}
