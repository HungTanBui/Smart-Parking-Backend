using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Application.Features.Violations;

namespace SmartParking.Session.API.BackgroundServices;

/// <summary>
/// Periodically monitors active parking sessions for pre-expiry warnings, reservation overstays,
/// and extended walk-in stays.
/// </summary>
public sealed class SessionOverstayMonitorWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OverstayMonitorOptions _options;
    private readonly ILogger<SessionOverstayMonitorWorker> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SessionOverstayMonitorWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory for resolving scoped monitoring dependencies.</param>
    /// <param name="options">Overstay monitor configuration options.</param>
    /// <param name="logger">Worker diagnostic logger.</param>
    public SessionOverstayMonitorWorker(
        IServiceScopeFactory scopeFactory,
        OverstayMonitorOptions options,
        ILogger<SessionOverstayMonitorWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Runs periodic overstay and pre-expiry monitoring sweeps when enabled.
    /// </summary>
    /// <param name="stoppingToken">Host shutdown cancellation token.</param>
    /// <returns>A background task tracking worker lifetime.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("SessionOverstayMonitorWorker is disabled via configuration.");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds));
        using var timer = new PeriodicTimer(interval);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            using var scope = _scopeFactory.CreateScope();

            try
            {
                var processor = scope.ServiceProvider.GetRequiredService<SessionOverstayMonitorProcessor>();
                await processor.ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SessionOverstayMonitorWorker sweep failed; will retry on next tick.");
            }

            try
            {
                var relocationProcessor = scope.ServiceProvider.GetRequiredService<OverstayRelocationProcessor>();
                await relocationProcessor.ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "OverstayRelocationProcessor sweep failed; will retry on next tick.");
            }
        }
    }
}
