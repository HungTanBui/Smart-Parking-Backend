using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.DTOs;

namespace SmartParking.Notification.API.Hubs;

/// <summary>
/// Methods the browser listens for.
/// </summary>
public interface INotificationHubClient
{
    /// <summary>
    /// A new notification for the connected user.
    /// </summary>
    /// <param name="notification">The notification.</param>
    Task NotificationReceived(NotificationDto notification);
}

/// <summary>
/// Push-only hub. A connection receives only its own user's notifications (Clients.User by JWT NameIdentifier);
/// there is deliberately no client-callable method that takes a user or group id.
/// </summary>
[Authorize]
public class NotificationHub : Hub<INotificationHubClient>
{
    /// <summary>Hub path, also routed by the gateway.</summary>
    public const string Path = "/hubs/notifications";
}

/// <summary>
/// <see cref="INotificationPusher"/> over SignalR.
/// </summary>
public class SignalRNotificationPusher : INotificationPusher
{
    private readonly IHubContext<NotificationHub, INotificationHubClient> _hub;

    /// <summary>
    /// Creates the pusher.
    /// </summary>
    /// <param name="hub">Hub context.</param>
    public SignalRNotificationPusher(IHubContext<NotificationHub, INotificationHubClient> hub) => _hub = hub;

    /// <summary>
    /// Sends to every connection of the user.
    /// </summary>
    /// <param name="userId">Normalised user id.</param>
    /// <param name="notification">The notification.</param>
    /// <param name="cancellationToken">Cancellation token (SignalR typed clients do not take one).</param>
    public Task PushAsync(string userId, NotificationDto notification, CancellationToken cancellationToken = default) =>
        _hub.Clients.User(userId).NotificationReceived(notification);
}
