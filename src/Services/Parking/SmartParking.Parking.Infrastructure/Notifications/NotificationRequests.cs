using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Contracts.Events.Notification;

namespace SmartParking.Parking.Infrastructure.Notifications;

/// <summary>Maps Parking notifications to the bus contract Notification Service consumes.</summary>
public static class NotificationRequests
{
    /// <summary>The bus message for a notification.</summary>
    /// <param name="message">The notification.</param>
    /// <returns>The bus message.</returns>
    public static SendNotificationRequested From(NotificationMessage message) =>
        new(message.UserId, message.Category, message.Title, message.Body, message.LinkUrl, message.ReferenceId, message.DedupKey, message.SendEmail);
}
