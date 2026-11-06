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
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Notification.API.Controllers;

/// <summary>
/// Body of PUT /api/v1/notifications/preferences.
/// </summary>
// The attribute targets the constructor parameter: MVC rejects validation metadata on a positional record's property.
public record UpdatePreferencesRequest([Required] bool? EmailEnabled);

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
        var result = await _sender.Send(new UpdatePreferencesCommand(CurrentUserId(), request.EmailEnabled!.Value), cancellationToken);
        return Ok(ApiResponse<NotificationPreferencesDto>.Ok(result, NotificationMessages.PreferencesUpdated));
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
