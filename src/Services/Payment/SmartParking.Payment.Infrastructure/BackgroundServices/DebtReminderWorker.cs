using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Common.Settings;

namespace SmartParking.Payment.Infrastructure.BackgroundServices;

/// <summary>
/// Background worker that periodically triggers <see cref="DebtReminderProcessor"/>
/// to notify drivers about unpaid parking session fees.
/// </summary>
public sealed class DebtReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DebtReminderOptions _options;
    private readonly ILogger<DebtReminderWorker> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="DebtReminderWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Factory used to create a DI scope per sweep.</param>
    /// <param name="options">Debt reminder scheduling options.</param>
    /// <param name="logger">Logger instance.</param>
    public DebtReminderWorker(
        IServiceScopeFactory scopeFactory,
        DebtReminderOptions options,
        ILogger<DebtReminderWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Runs periodic debt reminder sweeps until host shutdown is requested.
    /// </summary>
    /// <param name="stoppingToken">Token signaled on host shutdown.</param>
    /// <returns>A task representing the background worker lifetime.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMinutes = Math.Max(1, _options.PollIntervalMinutes);
        var period = TimeSpan.FromMinutes(intervalMinutes);
        _logger.LogInformation("DebtReminderWorker started with interval {IntervalMinutes} minute(s).", intervalMinutes);

        using var timer = new PeriodicTimer(period);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during debt reminder sweep.");
            }
        }

        _logger.LogInformation("DebtReminderWorker stopped.");
    }

    /// <summary>
    /// Executes a single debt reminder sweep inside a fresh dependency injection scope.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of reminders dispatched.</returns>
    internal async Task<int> ProcessOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<DebtReminderProcessor>();
        var sentCount = await processor.ProcessAsync(cancellationToken);

        if (sentCount > 0)
        {
            _logger.LogInformation("DebtReminderWorker dispatched {Count} reminder(s).", sentCount);
        }

        return sentCount;
    }
}
