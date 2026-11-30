using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Domain.Entities;

/// <summary>
/// One notification for one user. Named UserNotification because "Notification" is also this service's namespace.
/// </summary>
public class UserNotification
{
    /// <summary>Unique identifier of the notification.</summary>
    public Guid Id { get; private set; }

    /// <summary>Recipient user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Notification category.</summary>
    public NotificationCategory Category { get; private set; }

    /// <summary>Short title.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Body text.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>Optional relative in-app link path.</summary>
    public string? LinkUrl { get; private set; }

    /// <summary>Optional source record identifier.</summary>
    public string? ReferenceId { get; private set; }

    /// <summary>Key that makes the notification unique per user.</summary>
    public string DedupKey { get; private set; } = string.Empty;

    /// <summary>Whether the notification has been read.</summary>
    public bool IsRead { get; private set; }

    /// <summary>Timestamp (UTC) when the notification was first read.</summary>
    public DateTime? ReadAt { get; private set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Delivery status of the email channel.</summary>
    public EmailDeliveryStatus EmailStatus { get; private set; }

    /// <summary>Delivery status of the external push channel.</summary>
    public PushDeliveryStatus PushStatus { get; private set; } = PushDeliveryStatus.NotRequested;

    /// <summary>Urgency level of the notification.</summary>
    public NotificationPriority Priority { get; private set; } = NotificationPriority.Normal;

    private UserNotification() { }

    /// <summary>
    /// Creates an unread notification.
    /// </summary>
    /// <param name="userId">Recipient.</param>
    /// <param name="category">Category.</param>
    /// <param name="title">Short title.</param>
    /// <param name="body">Body text.</param>
    /// <param name="linkUrl">Optional relative app path.</param>
    /// <param name="referenceId">Optional id of the source record.</param>
    /// <param name="dedupKey">Key that makes the notification unique per user.</param>
    /// <param name="emailStatus">Initial email status.</param>
    /// <param name="createdAt">Creation time (UTC).</param>
    /// <param name="pushStatus">Initial external push status.</param>
    /// <param name="priority">Notification priority.</param>
    /// <returns>The new notification.</returns>
    public static UserNotification Create(
        Guid userId,
        NotificationCategory category,
        string title,
        string body,
        string? linkUrl,
        string? referenceId,
        string dedupKey,
        EmailDeliveryStatus emailStatus,
        DateTime createdAt,
        PushDeliveryStatus pushStatus = PushDeliveryStatus.NotRequested,
        NotificationPriority priority = NotificationPriority.Normal) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Category = category,
            Title = title,
            Body = body,
            LinkUrl = linkUrl,
            ReferenceId = referenceId,
            DedupKey = dedupKey,
            EmailStatus = emailStatus,
            PushStatus = pushStatus,
            Priority = priority,
            CreatedAt = createdAt
        };

    /// <summary>
    /// Marks the notification read; reading it again keeps the first read time.
    /// </summary>
    /// <param name="now">Current time (UTC).</param>
    public void MarkAsRead(DateTime now)
    {
        if (IsRead)
        {
            return;
        }

        IsRead = true;
        ReadAt = now;
    }

    /// <summary>
    /// Records the outcome of the email side.
    /// </summary>
    /// <param name="status">New email status.</param>
    public void SetEmailStatus(EmailDeliveryStatus status) => EmailStatus = status;

    /// <summary>
    /// Records the outcome of the external push side.
    /// </summary>
    /// <param name="status">New push delivery status.</param>
    public void SetPushStatus(PushDeliveryStatus status) => PushStatus = status;
}
