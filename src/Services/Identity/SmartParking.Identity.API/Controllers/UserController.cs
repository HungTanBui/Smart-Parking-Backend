using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers.Base;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Features.Users.Commands.LinkVneid;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Domain.Constants;

namespace SmartParking.Identity.API.Controllers;

[ApiController]
[Route("api/v1/user")]
[Route("api/user")]
[Authorize]
public class UserController : ApiControllerBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserController"/> class with the MediatR sender.
    /// </summary>
    /// <param name="sender">The MediatR sender instance for dispatching queries and commands.</param>
    public UserController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Retrieves the profile information of the currently authenticated user.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the user's profile details.</returns>
    [HttpGet("profile")]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            throw new UnauthorizedException(ErrorCodes.Unauthorized, ErrorCodes.MSG_UNAUTHORIZED_ACCESS);
        }

        var query = new GetProfileQuery(currentUserId.Value);
        var result = await _sender.Send(query, cancellationToken);

        var response = new UserProfileResponse(
            result.Email,
            result.FullName,
            result.PhoneNumber,
            result.RoleName,
            result.AvatarUrl,
            result.PasswordLastChanged,
            result.IsVneidVerified
        );

        return Ok(ApiResponse<UserProfileResponse>.Ok(response, ErrorCodes.MSG_PROFILE_RETRIEVED_SUCCESS));
    }

    /// <summary>
    /// Updates the profile information of the currently authenticated user.
    /// Supports both standard JSON payloads and multipart/form-data with file uploads.
    /// </summary>
    /// <param name="request">The update profile request containing modified user details.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the updated user profile.</returns>
    [HttpPatch("profile")]
    [Consumes("application/json", "multipart/form-data")]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateProfile(
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            throw new UnauthorizedException(ErrorCodes.Unauthorized, ErrorCodes.MSG_UNAUTHORIZED_ACCESS);
        }

        var command = new UpdateProfileCommand(
            currentUserId.Value,
            request.FullName,
            request.PhoneNumber,
            request.AvatarData,
            request.RemoveAvatar,
            request.AvatarUrl);

        var result = await _sender.Send(command, cancellationToken);

        var response = new UserProfileResponse(
            result.Email,
            result.FullName,
            result.PhoneNumber,
            result.RoleName,
            result.AvatarUrl,
            result.PasswordLastChanged,
            result.IsVneidVerified
        );

        return Ok(ApiResponse<UserProfileResponse>.Ok(response, ErrorCodes.MSG_PROFILE_UPDATED_SUCCESS));
    }

    /// <summary>
    /// Link VNeID to the current account using the code from the VNeID callback (PKCE).
    /// </summary>
    /// <param name="request">Authorization code, PKCE verifier, redirect URI and nonce from the VNeID callback.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A success message, or 401 when the user is not authenticated.</returns>
    [HttpPost("profile/vneid")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> LinkVneid([FromBody] LinkVneidRequest request, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            throw new UnauthorizedException(ErrorCodes.Unauthorized, ErrorCodes.MSG_UNAUTHORIZED_ACCESS);
        }

        await _sender.Send(new LinkVneidCommand(
            currentUserId.Value, request.Code, request.CodeVerifier, request.RedirectUri, request.Nonce), cancellationToken);

        return Ok(ApiResponse.SuccessResult(AuthMessages.VneidLinkedSuccess));
    }

    /// <summary>
    /// Changes the password of the currently authenticated user.
    /// Requires verification of the existing password before setting the new one.
    /// </summary>
    /// <param name="request">The change password request containing current and new credentials.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result indicating the success of the password change.</returns>
    [HttpPost("profile/change-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            throw new UnauthorizedException(ErrorCodes.Unauthorized, ErrorCodes.MSG_UNAUTHORIZED_ACCESS);
        }

        var command = new ChangePasswordCommand(currentUserId.Value, request.OldPassword, request.NewPassword);
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult(ErrorCodes.MSG_PASSWORD_CHANGE_SUCCESS));
    }

    /// <summary>
    /// Retrieves a paginated list of users with the 'Staff' role for personnel administration and lot assignment.
    /// Supports pagination (default pageSize: 6), search, and filtering by assignment status or parking lot.
    /// When called by a Manager, results are scoped to unassigned staff and staff assigned to lots the manager runs.
    /// </summary>
    /// <param name="page">The 1-based page number to retrieve.</param>
    /// <param name="pageSize">The number of staff records per page.</param>
    /// <param name="search">Optional search term matching name, email, phone, lot name, or lot code.</param>
    /// <param name="parkingLotId">Optional parking lot identifier filter.</param>
    /// <param name="isAssigned">Optional assignment status filter.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the paginated staff users.</returns>
    [HttpGet("staff")]
    [Authorize(Roles = "Admin,Manager")]
    [ProducesResponseType(typeof(ApiResponse<SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers.PagedStaffResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetStaffUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 6,
        [FromQuery] string? search = null,
        [FromQuery] string? parkingLotId = null,
        [FromQuery] bool? isAssigned = null,
        CancellationToken cancellationToken = default)
    {
        var callerUserId = User.GetUserId();
        string? callerRole = null;
        if (User.IsInRole(Roles.Admin))
        {
            callerRole = Roles.Admin;
        }
        else if (User.IsInRole(Roles.Manager))
        {
            callerRole = Roles.Manager;
            if (!callerUserId.HasValue)
            {
                throw new UnauthorizedException(ErrorCodes.Unauthorized, ErrorCodes.MSG_UNAUTHORIZED_ACCESS);
            }
        }

        var result = await _sender.Send(
            new SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers.GetStaffUsersQuery(
                page,
                pageSize,
                search,
                parkingLotId,
                isAssigned,
                callerUserId,
                callerRole),
            cancellationToken);

        return Ok(ApiResponse<SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers.PagedStaffResultDto>.Ok(
            result,
            ErrorCodes.MSG_STAFF_LIST_RETRIEVED_SUCCESS));
    }

    /// <summary>
    /// Update a specific staff member's profile information (full name, phone number) by an administrator or manager.
    /// The target must have the Staff role; a Manager may only edit staff working at a lot that manager runs.
    /// The email cannot be changed here: a different email returns 400 EMAIL_CHANGE_NOT_ALLOWED.
    /// </summary>
    /// <param name="userId">The unique identifier of the staff member to update.</param>
    /// <param name="request">The update profile request containing modified staff details.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the updated staff identifier.</returns>
    [HttpPatch("staff/{userId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    [ProducesResponseType(typeof(ApiResponse<StaffProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStaffProfile(
        Guid userId,
        [FromBody] UpdateStaffProfileRequest request,
        CancellationToken cancellationToken)
    {
        Guid? actingManagerUserId = null;
        if (User.IsInRole(Roles.Manager))
        {
            actingManagerUserId = User.GetUserId()
                ?? throw new UnauthorizedException(ErrorCodes.Unauthorized, ErrorCodes.MSG_UNAUTHORIZED_ACCESS);
        }

        var command = new UpdateProfileCommand(
            userId,
            request.FullName,
            request.PhoneNumber,
            null,
            false,
            null,
            request.Email,
            RequiredRole: Roles.Staff,
            ActingManagerUserId: actingManagerUserId);

        var result = await _sender.Send(command, cancellationToken);

        var response = new StaffProfileResponse(result.UserId);

        return Ok(ApiResponse<StaffProfileResponse>.Ok(response, ErrorCodes.MSG_STAFF_PROFILE_UPDATED_SUCCESS));
    }
}
