using MediatR;
using SmartParking.Parking.Application.Features.Slots.Commands.ReleaseExpiredSlotHolds;

namespace SmartParking.Parking.API.BackgroundServices;

/// <summary>
/// Periodically scans for parking slots stuck in <c>Reserved</c> past their <c>ReservedUntil</c> timestamp
/// and releases them back to <c>Available</c> (or queued Safety Switch status) with SignalR notification.
/// </summary>
public class ExpiredSlotHoldCleanupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiredSlotHoldCleanupWorker> _logger;
    private readonly TimeSpan _period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Initializes a new instance of <see cref="ExpiredSlotHoldCleanupWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory used to resolve scoped MediatR handlers.</param>
    /// <param name="logger">Logger instance.</param>
    public ExpiredSlotHoldCleanupWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiredSlotHoldCleanupWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Executes the periodic cleanup loop on a 30-second interval until host shutdown.
    /// </summary>
    /// <param name="stoppingToken">Host shutdown cancellation token.</param>
    /// <returns>A task representing the background execution loop.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ExpiredSlotHoldCleanupWorker has started (period {Period}s).", _period.TotalSeconds);

        using var timer = new PeriodicTimer(_period);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessExpiredSlotHoldsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while releasing expired reserved slot holds.");
            }
        }

        _logger.LogInformation("ExpiredSlotHoldCleanupWorker is stopping.");
    }

    /// <summary>
    /// Runs a single cleanup pass by dispatching <see cref="ReleaseExpiredSlotHoldsCommand"/> in a fresh DI scope.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of expired slot holds released.</returns>
    public async Task<int> ProcessExpiredSlotHoldsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var released = await sender.Send(new ReleaseExpiredSlotHoldsCommand(), cancellationToken);
        if (released > 0)
        {
            _logger.LogInformation("ExpiredSlotHoldCleanupWorker released {Count} expired slot hold(s).", released);
        }

        return released;
    }
}
