using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Maintenance;
using SmartParking.Notification.Application.Features.Push;

namespace SmartParking.Notification.Infrastructure.Push;

/// <summary>
/// In-memory bounded queue of notification ids waiting for external push delivery.
/// </summary>
public class NotificationPushQueue : INotificationPushQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(1000)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.DropWrite
    });

    /// <summary>Reader side for the background worker.</summary>
    public ChannelReader<Guid> Reader => _channel.Reader;

    /// <inheritdoc />
    public bool TryEnqueue(Guid notificationId) => _channel.Writer.TryWrite(notificationId);
}

/// <summary>
/// Sends queued external push notifications in the background outside the gRPC call.
/// </summary>
public class NotificationPushWorker : BackgroundService
{
    private readonly NotificationPushQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationPushWorker> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="NotificationPushWorker"/>.
    /// </summary>
    /// <param name="queue">In-memory push queue.</param>
    /// <param name="scopeFactory">Scope factory for scoped delivery dependencies.</param>
    /// <param name="logger">Logger.</param>
    public NotificationPushWorker(
        NotificationPushQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<NotificationPushWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Re-queues stranded pending pushes on startup and drains the push queue until shutdown.
    /// </summary>
    /// <param name="stoppingToken">Shutdown cancellation token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RequeuePendingAsync(stoppingToken);

        await foreach (var id in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<NotificationPushDelivery>().DeliverAsync(id, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Push worker failed for notification {NotificationId}", id);
            }
        }
    }

    private async Task RequeuePendingAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var count = await scope.ServiceProvider.GetRequiredService<NotificationMaintenance>().RequeuePendingPushesAsync(stoppingToken);
            if (count > 0)
            {
                _logger.LogInformation("Re-queued {Count} pending push notifications", count);
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Re-queueing pending push notifications failed");
        }
    }
}
