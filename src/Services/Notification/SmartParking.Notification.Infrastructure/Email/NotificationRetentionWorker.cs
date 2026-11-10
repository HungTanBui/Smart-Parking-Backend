using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Notification.Application.Features.Maintenance;

namespace SmartParking.Notification.Infrastructure.Email;

/// <summary>
/// Deletes notifications older than Notification:RetentionDays, at startup and then once a day,
/// so personal data is not kept longer than needed (storage limitation, Law 91/2025).
/// </summary>
public class NotificationRetentionWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly int _retentionDays;
    private readonly ILogger<NotificationRetentionWorker> _logger;

    /// <summary>
    /// Creates the worker.
    /// </summary>
    /// <param name="scopeFactory">Scope factory for scoped repositories.</param>
    /// <param name="configuration">Configuration (Notification:RetentionDays).</param>
    /// <param name="logger">Logger.</param>
    public NotificationRetentionWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<NotificationRetentionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _retentionDays = configuration.GetValue("Notification:RetentionDays", NotificationMaintenance.DefaultRetentionDays);
        _logger = logger;
    }

    /// <summary>
    /// Runs the cleanup now and then every day until shutdown.
    /// </summary>
    /// <param name="stoppingToken">Shutdown token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var deleted = await scope.ServiceProvider.GetRequiredService<NotificationMaintenance>().DeleteExpiredAsync(_retentionDays, stoppingToken);
                _logger.LogInformation("Retention cleanup deleted {Count} notifications older than {Days} days", deleted, _retentionDays);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // A down database must not stop the host; the next run tries again.
                _logger.LogError(ex, "Notification retention cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
