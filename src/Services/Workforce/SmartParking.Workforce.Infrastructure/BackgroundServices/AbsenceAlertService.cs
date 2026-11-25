using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.Infrastructure.BackgroundServices;

/// <summary>
/// Periodically dispatches <see cref="SendAbsenceAlertsCommand"/> to notify lot managers of unclocked-in shifts.
/// </summary>
public sealed class AbsenceAlertService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly AbsenceAlertOptions _options;
    private readonly ILogger<AbsenceAlertService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AbsenceAlertService"/> class.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory for resolving scoped handlers.</param>
    /// <param name="timeProvider">Application clock.</param>
    /// <param name="options">Absence alert configuration options.</param>
    /// <param name="logger">Logger.</param>
    public AbsenceAlertService(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        IOptions<AbsenceAlertOptions> options,
        ILogger<AbsenceAlertService> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Runs the periodic absence-alert check loop until cancellation.
    /// </summary>
    /// <param name="stoppingToken">Cancellation token signaled on host shutdown.</param>
    /// <returns>A task representing the background loop.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.IntervalSeconds));
        using var timer = new PeriodicTimer(interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                await sender.Send(
                    new SendAbsenceAlertsCommand(_timeProvider.GetUtcNow(), _options.GraceMinutes),
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Absence alert tick failed.");
            }
        }
    }
}
