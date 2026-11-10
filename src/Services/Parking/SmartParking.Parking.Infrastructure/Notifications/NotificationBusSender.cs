using MassTransit;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Notifications;

/// <summary>
/// Sends booking notifications to Notification Service over the message bus (ADR-001, replaces the gRPC call).
/// Callers send after their change is committed, so this goes straight to the bus, not through the outbox.
/// Keeps the sender contract: best effort, at most a couple of seconds, never throws. A notification lost while the
/// broker is down is accepted, as it was with gRPC; the booking itself is never failed by it.
/// </summary>
public class NotificationBusSender : INotificationSender
{
    /// <summary>Longest time a request waits for the broker.</summary>
    public static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(2);

    private readonly IBus _bus;
    private readonly ILogger<NotificationBusSender> _logger;

    /// <summary>Creates the sender.</summary>
    /// <param name="bus">The bus (not the scoped publisher, which would put the message in the outbox).</param>
    /// <param name="logger">Logger.</param>
    public NotificationBusSender(IBus bus, ILogger<NotificationBusSender> logger)
    {
        _bus = bus;
        _logger = logger;
    }

    /// <summary>Publishes the notification; failures and timeouts are logged and swallowed.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SendTimeout);
        try
        {
            await _bus.Publish(NotificationRequests.From(message), timeout.Token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Notification {DedupKey} not delivered: {ErrorType}", message.DedupKey, ex.GetType().Name);
        }
    }
}
