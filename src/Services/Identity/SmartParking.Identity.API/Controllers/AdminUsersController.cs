using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers.Base;
using SmartParking.Identity.API.Models;
using SmartParking.Identity.Application.Features.Users.Queries.GetManagers;
using SmartParking.Identity.Domain.Constants;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// User information for admins. For now only the list of managers (lot owners) that the admin picks from when
/// assigning a parking lot; full user management is a separate task.
/// </summary>
[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = Roles.Admin)]
public class AdminUsersController : ApiControllerBase
{
    public AdminUsersController(ISender sender) : base(sender)
    {
    }

    /// <summary>Danh sách tài khoản quản lý bãi (role Manager): id, email, họ tên, số điện thoại, đang hoạt động.</summary>
    [HttpGet("managers")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ManagerSummary>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetManagers(CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<ManagerSummary>>.Ok(await Sender.Send(new GetManagersQuery(), cancellationToken)));
}
