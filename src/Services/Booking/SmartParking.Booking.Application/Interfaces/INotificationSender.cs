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
/// <param name="SendPush">Whether to send an external WebPush/FCM notification as well.</param>
/// <param name="Priority">Optional notification priority ("Normal" or "High").</param>
public sealed record NotificationMessage(
    Guid UserId,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    string? ReferenceId,
    string DedupKey,
    bool SendEmail,
    bool SendPush = false,
    string? Priority = null);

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

    /// <summary>
    /// Sends a notification and returns whether the Notification Service accepted it (either newly created or already deduplicated).
    /// Returns false when delivery fails so periodic jobs can retry safely.
    /// </summary>
    /// <param name="message">The notification message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if delivered/deduplicated by Notification Service; false if transport failed.</returns>
    async Task<bool> TrySendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        await SendAsync(message, cancellationToken);
        return true;
    }
}
