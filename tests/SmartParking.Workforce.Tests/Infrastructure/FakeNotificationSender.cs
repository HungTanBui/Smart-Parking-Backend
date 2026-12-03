using System.Collections.Concurrent;
using SmartParking.Workforce.Application.Interfaces;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// In-memory stand-in for Notification Service gRPC in Workforce API tests.
/// </summary>
public sealed class FakeNotificationSender : INotificationSender
{
    private readonly ConcurrentQueue<NotificationMessage> _sent = new();

    /// <summary>Gets all notifications dispatched so far.</summary>
    public IReadOnlyCollection<NotificationMessage> Sent => _sent.ToArray();

    /// <summary>Clears all recorded notifications.</summary>
    public void Clear() => _sent.Clear();

    /// <inheritdoc />
    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }
}
