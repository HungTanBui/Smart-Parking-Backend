using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Services;

namespace SmartParking.Payment.Infrastructure.BackgroundServices;

/// <summary>
/// Background worker that periodically reconciles wallet/cash payments whose Booking confirmation
/// previously timed out or disconnected.
/// </summary>
public class WalletBookingReconciliationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WalletBookingReconciliationWorker> _logger;
    private readonly TimeSpan _period = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Initializes a new instance of <see cref="WalletBookingReconciliationWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory for resolving scoped repositories and gateways.</param>
    /// <param name="logger">Logger instance.</param>
    public WalletBookingReconciliationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<WalletBookingReconciliationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Runs periodic reconciliation sweeps after each timer interval until shutdown is requested.
    /// </summary>
    /// <param name="stoppingToken">Cancellation token signaled on host shutdown.</param>
    /// <returns>Background execution task.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("WalletBookingReconciliationWorker started with period {Period}s.", _period.TotalSeconds);
        using var timer = new PeriodicTimer(_period);

        // Wait for the first tick before polling so WebApplicationFactory tests do not race DB setup.
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IWalletBookingReconciliationService>();
                var resolved = await service.ReconcilePendingAsync(stoppingToken);
                if (resolved > 0)
                {
                    _logger.LogInformation("WalletBookingReconciliationWorker resolved {Count} pending payment(s).", resolved);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during wallet booking reconciliation sweep.");
            }
        }

        _logger.LogInformation("WalletBookingReconciliationWorker stopped.");
    }
}
