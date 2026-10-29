using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.API.Models;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Features.Users.Commands.LinkVneid;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

using SmartParking.Identity.API.Controllers.Base;

namespace SmartParking.Identity.API.Controllers;

[ApiController]
[Route("api/v1/user")]
[Route("api/user")]
[Authorize]
public class UserController : ApiControllerBase
{
    private readonly ISender _sender;

    public UserController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Get the current user's profile information with masked email and avatar.
    /// User ID is automatically extracted from JWT token.
    /// </summary>
    [HttpGet("profile")]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            return Unauthorized(ApiResponse.FailureResult("User is not authenticated."));
        }

        var result = await _sender.Send(new GetProfileQuery(currentUserId.Value), cancellationToken);

        var response = new UserProfileResponse(
            result.Email,
            result.FullName,
            result.PhoneNumber,
            result.RoleName,
            result.AvatarUrl,
            result.PasswordLastChanged,
            result.IsVneidVerified
        );

        return Ok(ApiResponse<UserProfileResponse>.Ok(response, "User profile retrieved successfully."));
    }

    /// <summary>
    /// Update current user account information (full name, phone number, avatar blob data).
    /// User ID is automatically extracted from JWT token.
    /// </summary>
    [HttpPatch("profile")]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateProfile(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            return Unauthorized(ApiResponse.FailureResult("User is not authenticated."));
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

        return Ok(ApiResponse<UserProfileResponse>.Ok(response, "User profile updated successfully."));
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
            return Unauthorized(ApiResponse.FailureResult("User is not authenticated."));
        }

        await _sender.Send(new LinkVneidCommand(
            currentUserId.Value, request.Code, request.CodeVerifier, request.RedirectUri, request.Nonce), cancellationToken);

        return Ok(ApiResponse.SuccessResult("Đã liên kết VNeID với tài khoản."));
    }

    /// <summary>
    /// Change password for current logged-in user.
    /// User ID is automatically extracted from JWT token.
    /// </summary>
    [HttpPost("profile/change-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetUserId();
        if (!currentUserId.HasValue)
        {
            return Unauthorized(ApiResponse.FailureResult("User is not authenticated."));
        }

        var command = new ChangePasswordCommand(currentUserId.Value, request.OldPassword, request.NewPassword);
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult("Mật khẩu đã được thay đổi thành công."));
    }

    /// <summary>
    /// Retrieves a paginated list of users with the 'Staff' role for personnel administration and lot assignment.
    /// Supports pagination (default pageSize: 6), search, and filtering by assignment status or parking lot.
    /// </summary>
    [HttpGet("staff")]
    [Authorize(Roles = "Admin,Manager")]
    [ProducesResponseType(typeof(ApiResponse<SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers.PagedStaffResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStaffUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 6,
        [FromQuery] string? search = null,
        [FromQuery] string? parkingLotId = null,
        [FromQuery] bool? isAssigned = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(
            new SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers.GetStaffUsersQuery(
                page,
                pageSize,
                search,
                parkingLotId,
                isAssigned),
            cancellationToken);

        return Ok(ApiResponse<SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers.PagedStaffResultDto>.Ok(
            result,
            "Danh sách nhân viên vận hành"));
    }

    /// <summary>
    /// Update a specific staff member's profile information (full name, phone number, email) by an administrator or manager.
    /// </summary>
    /// <param name="userId">The unique identifier of the staff member to update.</param>
    /// <param name="request">The update profile request containing modified staff details.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the updated user profile.</returns>
    [HttpPatch("staff/{userId:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStaffProfile(
        Guid userId,
        [FromBody] UpdateStaffProfileRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateProfileCommand(
            userId,
            request.FullName,
            request.PhoneNumber,
            null,
            false,
            null,
            request.Email);

        var result = await _sender.Send(command, cancellationToken);

        var response = new UserProfileResponse(
            result.Email,
            result.FullName,
            result.PhoneNumber,
            result.RoleName,
            result.AvatarUrl,
            result.PasswordLastChanged
        );

        return Ok(ApiResponse<UserProfileResponse>.Ok(response, "Cập nhật thông tin nhân viên thành công."));
    }
}
