using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Application.Features.Notifications.Commands.MarkAllNotificationsRead;
using SmartParking.Notification.Application.Features.Notifications.Commands.MarkNotificationRead;
using SmartParking.Notification.Application.Features.Notifications.Queries.GetNotifications;
using SmartParking.Notification.Application.Features.Notifications.Queries.GetUnreadCount;
using SmartParking.Notification.Application.Features.Preferences;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Notification.API.Controllers;

/// <summary>
/// Body of PUT /api/v1/notifications/preferences.
/// </summary>
/// <param name="EmailEnabled">Whether notification emails are enabled.</param>
/// <param name="PushEnabled">Optional toggle for external push notifications; null preserves the existing setting.</param>
// The attribute targets the constructor parameter: MVC rejects validation metadata on a positional record's property.
public record UpdatePreferencesRequest([Required] bool? EmailEnabled, bool? PushEnabled = null);

/// <summary>
/// Body of POST /api/v1/notifications/devices.
/// </summary>
/// <param name="Platform">Target push platform ("WebPush" or "Fcm").</param>
/// <param name="EndpointOrToken">Web Push endpoint URL or FCM device token.</param>
/// <param name="P256dh">Base64url-encoded P-256 public key for WebPush.</param>
/// <param name="Auth">Base64url-encoded auth secret for WebPush.</param>
/// <param name="DeviceName">Optional friendly device label.</param>
public record RegisterPushDeviceRequest(
    [Required] string? Platform,
    [Required] string? EndpointOrToken,
    string? P256dh = null,
    string? Auth = null,
    string? DeviceName = null);

/// <summary>
/// Body of POST /api/v1/notifications/devices/unregister.
/// </summary>
/// <param name="EndpointOrToken">Web Push endpoint URL or FCM device token to deactivate.</param>
public record UnregisterPushDeviceRequest([Required] string? EndpointOrToken);

/// <summary>
/// The signed-in user's notifications. The user id always comes from the JWT, never from the request.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    public NotificationsController(ISender sender) => _sender = sender;

    /// <summary>
    /// Lists notifications, newest first.
    /// </summary>
    /// <param name="page">1-based page.</param>
    /// <param name="pageSize">Page size (max 50).</param>
    /// <param name="unreadOnly">Only unread ones.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One page.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedNotificationsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetNotificationsQuery(CurrentUserId(), unreadOnly, page, pageSize), cancellationToken);
        return Ok(ApiResponse<PagedNotificationsDto>.Ok(result, NotificationMessages.ListRetrieved));
    }

    /// <summary>
    /// Counts unread notifications.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The count.</returns>
    [HttpGet("unread-count")]
    [ProducesResponseType(typeof(ApiResponse<UnreadCountDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUnreadCount(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetUnreadCountQuery(CurrentUserId()), cancellationToken);
        return Ok(ApiResponse<UnreadCountDto>.Ok(result, NotificationMessages.UnreadCountRetrieved));
    }

    /// <summary>
    /// Marks one notification read. Someone else's id returns 404.
    /// </summary>
    /// <param name="id">Notification id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated notification.</returns>
    [HttpPatch("{id:guid}/read")]
    [ProducesResponseType(typeof(ApiResponse<NotificationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new MarkNotificationReadCommand(CurrentUserId(), id), cancellationToken);
        return Ok(ApiResponse<NotificationDto>.Ok(result, NotificationMessages.MarkedRead));
    }

    /// <summary>
    /// Marks all of the user's notifications read.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many changed.</returns>
    [HttpPatch("read-all")]
    [ProducesResponseType(typeof(ApiResponse<MarkAllReadResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new MarkAllNotificationsReadCommand(CurrentUserId()), cancellationToken);
        return Ok(ApiResponse<MarkAllReadResultDto>.Ok(result, NotificationMessages.AllMarkedRead));
    }

    /// <summary>
    /// Gets the user's channel choices.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The preferences.</returns>
    [HttpGet("preferences")]
    [ProducesResponseType(typeof(ApiResponse<NotificationPreferencesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPreferences(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetPreferencesQuery(CurrentUserId()), cancellationToken);
        return Ok(ApiResponse<NotificationPreferencesDto>.Ok(result, NotificationMessages.PreferencesRetrieved));
    }

    /// <summary>
    /// Saves the user's channel choices.
    /// </summary>
    /// <param name="request">The new choices.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved preferences.</returns>
    [HttpPut("preferences")]
    [ProducesResponseType(typeof(ApiResponse<NotificationPreferencesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdatePreferences([FromBody] UpdatePreferencesRequest request, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new UpdatePreferencesCommand(CurrentUserId(), request.EmailEnabled!.Value, request.PushEnabled),
            cancellationToken);
        return Ok(ApiResponse<NotificationPreferencesDto>.Ok(result, NotificationMessages.PreferencesUpdated));
    }

    /// <summary>
    /// Gets the public Web Push configuration (enabled flag and VAPID public key).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Public Web Push configuration.</returns>
    [HttpGet("push-config")]
    [ProducesResponseType(typeof(ApiResponse<PushConfigDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPushConfig(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetPushConfigQuery(), cancellationToken);
        return Ok(ApiResponse<PushConfigDto>.Ok(result, NotificationMessages.PushConfigRetrieved));
    }

    /// <summary>
    /// Lists active push devices registered for the signed-in user.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Active push devices.</returns>
    [HttpGet("devices")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PushDeviceDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPushDevices(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetPushDevicesQuery(CurrentUserId()), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PushDeviceDto>>.Ok(result, NotificationMessages.PushDevicesRetrieved));
    }

    /// <summary>
    /// Registers or refreshes a push subscription/device for the signed-in user.
    /// </summary>
    /// <param name="request">Device registration details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The registered push device.</returns>
    [HttpPost("devices")]
    [ProducesResponseType(typeof(ApiResponse<PushDeviceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RegisterPushDevice([FromBody] RegisterPushDeviceRequest request, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new RegisterPushDeviceCommand(
                CurrentUserId(),
                request.Platform!,
                request.EndpointOrToken!,
                request.P256dh,
                request.Auth,
                request.DeviceName),
            cancellationToken);
        return Ok(ApiResponse<PushDeviceDto>.Ok(result, NotificationMessages.PushDeviceRegistered));
    }

    /// <summary>
    /// Deactivates a push device owned by the signed-in user. Someone else's device id returns 404.
    /// </summary>
    /// <param name="id">Push device identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Confirmation envelope.</returns>
    [HttpDelete("devices/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePushDevice(Guid id, CancellationToken cancellationToken)
    {
        await _sender.Send(new DeletePushDeviceCommand(CurrentUserId(), id), cancellationToken);
        return Ok(ApiResponse.SuccessResult(NotificationMessages.PushDeviceDeleted));
    }

    /// <summary>
    /// Deactivates a push device matching the provided endpoint URL or token for the signed-in user.
    /// </summary>
    /// <param name="request">Endpoint or token to unregister.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Confirmation envelope.</returns>
    [HttpPost("devices/unregister")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UnregisterPushDevice([FromBody] UnregisterPushDeviceRequest request, CancellationToken cancellationToken)
    {
        await _sender.Send(new UnregisterPushDeviceCommand(CurrentUserId(), request.EndpointOrToken!), cancellationToken);
        return Ok(ApiResponse.SuccessResult(NotificationMessages.PushDeviceUnregistered));
    }

    /// <summary>
    /// Reads the user id from the JWT.
    /// </summary>
    /// <returns>The user id.</returns>
    private Guid CurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : throw new UnauthorizedException();
    }
}
