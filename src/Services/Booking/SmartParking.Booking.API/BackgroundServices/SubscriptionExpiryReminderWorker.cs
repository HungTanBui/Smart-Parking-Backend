using MediatR;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.NotifyExpiringSubscriptions;

namespace SmartParking.Booking.API.BackgroundServices;

/// <summary>
/// Background worker that periodically scans active monthly subscriptions approaching expiration
/// and sends idempotent reminder notifications via Notification Service.
/// </summary>
public class SubscriptionExpiryReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubscriptionExpiryReminderWorker> _logger;
    private readonly TimeSpan _period;

    /// <summary>
    /// Initializes a new instance of <see cref="SubscriptionExpiryReminderWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="options">Optional booking options supplying scan interval.</param>
    public SubscriptionExpiryReminderWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<SubscriptionExpiryReminderWorker> logger,
        BookingOptions? options = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        var intervalMinutes = options is { ExpiringReminderIntervalMinutes: > 0 }
            ? options.ExpiringReminderIntervalMinutes
            : BookingOptions.DefaultExpiringReminderIntervalMinutes;
        _period = TimeSpan.FromMinutes(intervalMinutes);
    }

    /// <summary>
    /// Runs an initial scan shortly after startup and then periodically on <see cref="_period"/>.
    /// </summary>
    /// <param name="stoppingToken">Stopping token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SubscriptionExpiryReminderWorker has started (period {PeriodMinutes}m).", _period.TotalMinutes);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            await RunReminderCycleAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred during initial monthly subscription expiry reminder scan.");
        }

        using var timer = new PeriodicTimer(_period);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunReminderCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while scanning expiring monthly subscriptions.");
            }
        }

        _logger.LogInformation("SubscriptionExpiryReminderWorker is stopping.");
    }

    /// <summary>
    /// Executes one scan-and-notify pass through MediatR inside an isolated DI scope.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of notifications dispatched in this pass.</returns>
    public async Task<int> RunReminderCycleAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var sent = await sender.Send(new NotifyExpiringSubscriptionsCommand(), cancellationToken);
        if (sent > 0)
        {
            _logger.LogInformation("Sent {Count} monthly subscription expiry reminder(s).", sent);
        }

        return sent;
    }
}
