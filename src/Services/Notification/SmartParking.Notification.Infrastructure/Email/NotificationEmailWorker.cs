using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Email;

namespace SmartParking.Notification.Infrastructure.Email;

/// <summary>
/// In-memory queue of notification ids waiting for email.
/// </summary>
public class NotificationEmailQueue : INotificationEmailQueue
{
    // shortcut: in-memory, so queued emails are lost on restart (they stay Pending); move to a broker if that matters.
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(1000)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.DropWrite
    });

    /// <summary>Reader side for the worker.</summary>
    public ChannelReader<Guid> Reader => _channel.Reader;

    /// <summary>
    /// Queues an id.
    /// </summary>
    /// <param name="notificationId">Notification id.</param>
    /// <returns>False when the queue is full.</returns>
    public bool TryEnqueue(Guid notificationId) => _channel.Writer.TryWrite(notificationId);
}

/// <summary>
/// Sends queued notification emails one by one, outside the gRPC call.
/// </summary>
public class NotificationEmailWorker : BackgroundService
{
    private readonly NotificationEmailQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly string _appBaseUrl;
    private readonly ILogger<NotificationEmailWorker> _logger;

    /// <summary>
    /// Creates the worker.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="scopeFactory">Scope factory for scoped repositories.</param>
    /// <param name="configuration">Configuration (Notification:AppBaseUrl).</param>
    /// <param name="logger">Logger.</param>
    public NotificationEmailWorker(
        NotificationEmailQueue queue,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<NotificationEmailWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _appBaseUrl = configuration["Notification:AppBaseUrl"] ?? NotificationEmailTemplate.DefaultAppBaseUrl;
        _logger = logger;
    }

    /// <summary>
    /// Reads the queue until shutdown.
    /// </summary>
    /// <param name="stoppingToken">Shutdown token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var id in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<NotificationEmailDelivery>().DeliverAsync(id, _appBaseUrl, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Email worker failed for notification {NotificationId}", id);
            }
        }
    }
}
