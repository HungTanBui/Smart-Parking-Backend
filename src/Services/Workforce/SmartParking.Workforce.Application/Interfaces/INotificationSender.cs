namespace SmartParking.Workforce.Application.Interfaces;

/// <summary>A notification for one user, sent to Notification Service.</summary>
/// <param name="UserId">Recipient.</param>
/// <param name="Category">Booking, Payment, Session or Shift.</param>
/// <param name="Title">Short title.</param>
/// <param name="Body">Body text; never a full plate or email.</param>
/// <param name="LinkUrl">Relative app path, or null.</param>
/// <param name="ReferenceId">Id of the source record.</param>
/// <param name="DedupKey">Same key for the same user is delivered once, so retries are safe.</param>
/// <param name="SendEmail">Also email it (if the user keeps email on).</param>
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
/// Best-effort notification delivery. Call it only after the change is committed; it never throws,
/// so a Notification Service outage cannot fail or slow a workforce operation for more than the call deadline.
/// </summary>
public interface INotificationSender
{
    /// <summary>Sends the notification; failures are logged and swallowed.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous send operation.</returns>
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken);
}
