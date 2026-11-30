using SmartParking.Notification.Domain.Entities;

namespace SmartParking.Notification.Application.DTOs;

/// <summary>
/// A notification as the client sees it (REST and the hub event "NotificationReceived").
/// </summary>
/// <param name="Id">Notification identifier.</param>
/// <param name="Category">Notification category name.</param>
/// <param name="Title">Notification title.</param>
/// <param name="Body">Notification body.</param>
/// <param name="LinkUrl">Optional relative link path.</param>
/// <param name="IsRead">Whether the notification has been read.</param>
/// <param name="CreatedAt">Creation timestamp (UTC).</param>
/// <param name="Priority">Notification priority (Normal or High).</param>
public record NotificationDto(
    Guid Id,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    bool IsRead,
    DateTime CreatedAt,
    string Priority = "Normal")
{
    /// <summary>
    /// Maps an entity to the DTO.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The DTO.</returns>
    public static NotificationDto From(UserNotification entity) =>
        new(
            entity.Id,
            entity.Category.ToString(),
            entity.Title,
            entity.Body,
            entity.LinkUrl,
            entity.IsRead,
            entity.CreatedAt,
            entity.Priority.ToString());
}

/// <summary>
/// One page of notifications.
/// </summary>
/// <param name="Items">Items on the current page.</param>
/// <param name="TotalCount">Total matching notifications.</param>
/// <param name="Page">Current 1-based page number.</param>
/// <param name="PageSize">Page size.</param>
public record PagedNotificationsDto(IReadOnlyList<NotificationDto> Items, int TotalCount, int Page, int PageSize);

/// <summary>
/// Unread count.
/// </summary>
/// <param name="Count">Number of unread notifications.</param>
public record UnreadCountDto(int Count);

/// <summary>
/// How many notifications read-all changed.
/// </summary>
/// <param name="Updated">Number of rows marked as read.</param>
public record MarkAllReadResultDto(int Updated);

/// <summary>
/// The user's channel choices.
/// </summary>
/// <param name="EmailEnabled">Whether email notifications are enabled.</param>
/// <param name="PushEnabled">Whether external push notifications are enabled.</param>
public record NotificationPreferencesDto(bool EmailEnabled, bool PushEnabled = true);

/// <summary>
/// Public Web Push configuration exposed to authenticated clients for browser subscription.
/// </summary>
/// <param name="WebPushEnabled">Whether Web Push delivery is enabled on the server.</param>
/// <param name="VapidPublicKey">Base64url-encoded VAPID P-256 public key when enabled, or null.</param>
public record PushConfigDto(bool WebPushEnabled, string? VapidPublicKey);

/// <summary>
/// A registered push device belonging to the current user.
/// </summary>
/// <param name="Id">Device identifier.</param>
/// <param name="Platform">Push platform (WebPush or Fcm).</param>
/// <param name="EndpointOrToken">Web Push subscription endpoint or FCM registration token.</param>
/// <param name="DeviceName">Optional human-friendly device name.</param>
/// <param name="IsActive">Whether the subscription is currently active.</param>
/// <param name="CreatedAtUtc">Registration timestamp (UTC).</param>
/// <param name="LastSeenAtUtc">Last refresh/seen timestamp (UTC).</param>
public record PushDeviceDto(
    Guid Id,
    string Platform,
    string EndpointOrToken,
    string? DeviceName,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime LastSeenAtUtc)
{
    /// <summary>
    /// Maps a <see cref="UserPushDevice"/> entity to its DTO representation.
    /// </summary>
    /// <param name="entity">The push device entity.</param>
    /// <returns>The push device DTO.</returns>
    public static PushDeviceDto From(UserPushDevice entity) =>
        new(
            entity.Id,
            entity.Platform.ToString(),
            entity.EndpointOrToken,
            entity.DeviceName,
            entity.IsActive,
            entity.CreatedAtUtc,
            entity.LastSeenAtUtc);
}

/// <summary>
/// Outcome of an internal Send.
/// </summary>
/// <param name="NotificationId">Notification identifier.</param>
/// <param name="Created">True if newly created; false if deduplicated.</param>
public record SendNotificationResult(Guid NotificationId, bool Created);
