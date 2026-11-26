using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers.Base;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserStats;
using SmartParking.Identity.Domain.Constants;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// Controller managing user accounts, roles, statuses, and administrative operations.
/// Accessible exclusively by system administrators.
/// </summary>
[ApiController]
[Route("api/v1/admin/users")]
[Route("api/admin/users")]
[Authorize(Roles = Roles.Admin)]
public class AdminUsersController : ApiControllerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AdminUsersController"/> class with the MediatR sender.
    /// </summary>
    /// <param name="sender">The MediatR sender instance for dispatching queries and commands.</param>
    public AdminUsersController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Retrieves a paginated list of user accounts with optional filtering and keyword search.
    /// </summary>
    /// <param name="page">The page number to retrieve (1-based, defaults to 1).</param>
    /// <param name="pageSize">The number of records per page (defaults to 7, clamped between 1 and 50).</param>
    /// <param name="search">Optional search keyword matching full name, email, or phone number.</param>
    /// <param name="role">Optional role filter ("all", "admin", "manager", "staff", "user").</param>
    /// <param name="status">Optional status filter ("all", "active", "inactive").</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the paginated user accounts.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedUsersResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 6,
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPagedUsersQuery(page, pageSize, search, role, status);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<PagedUsersResultDto>.Ok(result, AdminUserMessages.UserListRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves all user accounts currently assigned the Manager role.
    /// </summary>
    /// <param name="isActiveOnly">Optional flag to filter active manager accounts only.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the read-only list of manager accounts.</returns>
    [HttpGet("managers")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ManagerOptionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetManagers(
        [FromQuery] bool? isActiveOnly = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetManagersQuery(isActiveOnly);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ManagerOptionDto>>.Ok(result, AdminUserMessages.ManagerListRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves high-level user statistics aggregated by role and active status.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the aggregated user statistics.</returns>
    [HttpGet("stats")]
    [ProducesResponseType(typeof(ApiResponse<UserManagementStatsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(CancellationToken cancellationToken)
    {
        var query = new GetUserStatsQuery();
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<UserManagementStatsDto>.Ok(result, AdminUserMessages.UserStatsRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves detailed profile and account information for a user by unique identifier or email.
    /// </summary>
    /// <param name="userId">The unique identifier (GUID) or email address of the user.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the user details.</returns>
    [HttpGet("{userId}")]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserById(string userId, CancellationToken cancellationToken)
    {
        var query = new GetUserByIdQuery(userId);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<ManagedUserDto>.Ok(result, AdminUserMessages.UserDetailsRetrievedSuccess));
    }

    /// <summary>
    /// Creates a new user account with designated credentials, role, and initial activation status.
    /// </summary>
    /// <param name="request">The creation payload containing user profile, credentials, and role.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the newly created user account details.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateUserCommand(
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Password,
            request.Role,
            request.IsActive
        );

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ManagedUserDto>.Ok(result, AdminUserMessages.UserCreatedSuccess));
    }

    /// <summary>
    /// Updates the assigned system role of a target user account. Enforces safeguard preventing admin self-demotion.
    /// </summary>
    /// <param name="userId">The unique identifier (GUID) or email of the user account to update.</param>
    /// <param name="request">The update payload specifying the new role ("admin", "manager", "staff", "user").</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the updated user account details.</returns>
    [HttpPatch("{userId}/role")]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateRole(string userId, [FromBody] UpdateUserRoleRequest request, CancellationToken cancellationToken)
    {
        var currentAdminId = User.GetUserId();
        var command = new UpdateUserRoleCommand(userId, request.Role, currentAdminId, request.Reason);
        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<ManagedUserDto>.Ok(result, AdminUserMessages.UserRoleUpdatedSuccess));
    }

    /// <summary>
    /// Toggles the active status of a user account. Enforces safeguard preventing admin self-deactivation.
    /// </summary>
    /// <param name="userId">The unique identifier (GUID) or email of the user account.</param>
    /// <param name="request">The update payload specifying the new active status.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the updated user status.</returns>
    [HttpPatch("{userId}/status")]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ToggleStatus(string userId, [FromBody] ToggleUserStatusRequest request, CancellationToken cancellationToken)
    {
        var currentAdminId = User.GetUserId();
        var command = new ToggleUserStatusCommand(userId, request.IsActive, currentAdminId, request.Reason);
        var result = await Sender.Send(command, cancellationToken);
        var msg = request.IsActive ? AdminUserMessages.UserActivatedSuccess : AdminUserMessages.UserDeactivatedSuccess;
        return Ok(ApiResponse<ManagedUserDto>.Ok(result, msg));
    }

    /// <summary>
    /// Permanently deletes a user account and revokes active sessions. Enforces safeguard preventing admin self-deletion.
    /// </summary>
    /// <param name="userId">The unique identifier (GUID) or email of the user account to delete.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result indicating successful account deletion.</returns>
    [HttpDelete("{userId}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteUser(string userId, [FromBody] DeleteUserRequest? request, CancellationToken cancellationToken)
    {
        var currentAdminId = User.GetUserId();
        var command = new DeleteUserCommand(userId, currentAdminId, request?.Reason);
        await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse.SuccessResult(AdminUserMessages.UserDeletedSuccess));
    }
}
