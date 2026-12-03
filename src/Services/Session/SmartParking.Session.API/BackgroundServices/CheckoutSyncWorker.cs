using SmartParking.Session.Application.Features.Sessions.Services;

namespace SmartParking.Session.API.BackgroundServices;

/// <summary>
/// Periodically retries deferred check-out fee reconciliation, Booking reservation completion,
/// and Parking slot release stored in <c>CheckoutSyncTasks</c>.
/// </summary>
public sealed class CheckoutSyncWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CheckoutSyncWorker> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="CheckoutSyncWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory for resolving scoped synchronization dependencies.</param>
    /// <param name="logger">Worker diagnostic logger.</param>
    public CheckoutSyncWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<CheckoutSyncWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Runs periodic synchronization sweeps after waiting the first tick interval.
    /// </summary>
    /// <param name="stoppingToken">Host shutdown cancellation token.</param>
    /// <returns>A background task tracking worker lifetime.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<CheckoutSyncProcessor>();
                var synced = await processor.ProcessDueTasksAsync(25, stoppingToken);
                if (synced > 0)
                {
                    _logger.LogInformation("CheckoutSyncWorker synchronized {Count} deferred check-out task(s).", synced);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "CheckoutSyncWorker sweep failed; will retry on next tick.");
            }
        }
    }
}
