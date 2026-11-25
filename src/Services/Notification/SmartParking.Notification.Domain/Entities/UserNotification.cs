using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Domain.Entities;

/// <summary>
/// One notification for one user. Named UserNotification because "Notification" is also this service's namespace.
/// </summary>
public class UserNotification
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public NotificationCategory Category { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string? LinkUrl { get; private set; }
    public string? ReferenceId { get; private set; }
    public string DedupKey { get; private set; } = string.Empty;
    public bool IsRead { get; private set; }
    public DateTime? ReadAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public EmailDeliveryStatus EmailStatus { get; private set; }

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
        DateTime createdAt) =>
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
}
