namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// A notification message to be sent to a user.
/// </summary>
/// <param name="UserId">Recipient user ID.</param>
/// <param name="Category">Category (e.g., Booking).</param>
/// <param name="Title">Short notification title.</param>
/// <param name="Body">Notification body text.</param>
/// <param name="LinkUrl">Optional relative app URL link.</param>
/// <param name="ReferenceId">Source entity ID.</param>
/// <param name="DedupKey">Deduplication key for idempotency.</param>
/// <param name="SendEmail">Whether to send an email notification as well.</param>
public sealed record NotificationMessage(
    Guid UserId,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    string? ReferenceId,
    string DedupKey,
    bool SendEmail);

/// <summary>
/// Best-effort notification delivery contract.
/// </summary>
public interface INotificationSender
{
    /// <summary>
    /// Sends a notification asynchronously. Failures must be logged and swallowed.
    /// </summary>
    /// <param name="message">The notification message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default);
}
