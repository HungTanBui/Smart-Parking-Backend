using SmartParking.Parking.Application.Features.Pricing;

namespace SmartParking.Parking.API.BackgroundServices;

/// <summary>
/// Refreshes every lot's dynamic pricing nearly-full state once a minute (SRS 3.5.2 hysteresis), so a lot that filled
/// up or emptied between two check-ins is priced from the right state.
/// </summary>
public class OccupancySurgeWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OccupancySurgeWorker> _logger;
    private readonly TimeSpan _period = TimeSpan.FromMinutes(1);

    public OccupancySurgeWorker(IServiceScopeFactory scopeFactory, ILogger<OccupancySurgeWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Runs <see cref="OccupancySurgeTracker.RefreshAllAsync"/> on a timer until the host stops.
    /// </summary>
    /// <param name="stoppingToken">Host stopping token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_period);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var tracker = scope.ServiceProvider.GetRequiredService<OccupancySurgeTracker>();
                var changed = await tracker.RefreshAllAsync(DateTime.UtcNow, stoppingToken);
                if (changed > 0)
                {
                    _logger.LogInformation("Dynamic pricing nearly-full state changed for {Count} lot(s).", changed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A failed round only delays the state; check-in still refreshes the lot it prices
                _logger.LogError(ex, "Refreshing the dynamic pricing nearly-full state failed.");
            }
        }
    }
}
