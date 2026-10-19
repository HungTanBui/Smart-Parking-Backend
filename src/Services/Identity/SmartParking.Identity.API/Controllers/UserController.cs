using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.API.Models;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

using SmartParking.Identity.API.Controllers.Base;

namespace SmartParking.Identity.API.Controllers;

[ApiController]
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
            result.PasswordLastChanged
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
            result.PasswordLastChanged
        );

        return Ok(ApiResponse<UserProfileResponse>.Ok(response, "User profile updated successfully."));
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
}
