using SmartParking.Notification.Application.DTOs;

namespace SmartParking.Notification.Application.Common.Interfaces;

/// <summary>
/// Pushes a notification to the user's open browser tabs (SignalR).
/// </summary>
public interface INotificationPusher
{
    /// <summary>
    /// Sends the notification to every connection of the user.
    /// </summary>
    /// <param name="userId">Normalised user id ("D" format), matching the JWT NameIdentifier.</param>
    /// <param name="notification">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PushAsync(string userId, NotificationDto notification, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hands a notification to the background email sender so Send never waits on SMTP.
/// </summary>
public interface INotificationEmailQueue
{
    /// <summary>
    /// Queues the email for a stored notification.
    /// </summary>
    /// <param name="notificationId">Notification id.</param>
    /// <returns>False when the queue is full.</returns>
    bool TryEnqueue(Guid notificationId);
}
