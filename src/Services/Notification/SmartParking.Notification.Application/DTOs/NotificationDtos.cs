using SmartParking.Notification.Domain.Entities;

namespace SmartParking.Notification.Application.DTOs;

/// <summary>
/// A notification as the client sees it (REST and the hub event "NotificationReceived").
/// </summary>
public record NotificationDto(
    Guid Id,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    bool IsRead,
    DateTime CreatedAt)
{
    /// <summary>
    /// Maps an entity to the DTO.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The DTO.</returns>
    public static NotificationDto From(UserNotification entity) =>
        new(entity.Id, entity.Category.ToString(), entity.Title, entity.Body, entity.LinkUrl, entity.IsRead, entity.CreatedAt);
}

/// <summary>
/// One page of notifications.
/// </summary>
public record PagedNotificationsDto(IReadOnlyList<NotificationDto> Items, int TotalCount, int Page, int PageSize);

/// <summary>
/// Unread count.
/// </summary>
public record UnreadCountDto(int Count);

/// <summary>
/// How many notifications read-all changed.
/// </summary>
public record MarkAllReadResultDto(int Updated);

/// <summary>
/// The user's channel choices.
/// </summary>
public record NotificationPreferencesDto(bool EmailEnabled);

/// <summary>
/// Outcome of an internal Send.
/// </summary>
public record SendNotificationResult(Guid NotificationId, bool Created);
