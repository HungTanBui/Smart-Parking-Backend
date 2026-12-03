using SmartParking.Booking.Application.Features.Reservations.Commands.HoldUpcomingReservations;
using MediatR;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;

namespace SmartParking.Booking.API.BackgroundServices;

/// <summary>
/// Background worker that periodically scans and expires pending reservations exceeding 15 minutes,
/// releasing slot holds back to Available via Parking Service.
/// </summary>
public class ReservationExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReservationExpirationWorker> _logger;
    private readonly TimeSpan _period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long past the hold a reservation stays pending while Payment cannot be reached.
    /// </summary>
    public const int PaymentOutageGraceMinutes = 15;

    /// <summary>
    /// Initializes a new instance of <see cref="ReservationExpirationWorker"/>.
    /// </summary>
    /// <param name="scopeFactory">Service scope factory.</param>
    /// <param name="logger">Logger.</param>
    public ReservationExpirationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ReservationExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Execution loop scanning for expired reservations.
    /// </summary>
    /// <param name="stoppingToken">Stopping token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ReservationExpirationWorker has started (period {Period}s).", _period.TotalSeconds);

        using var timer = new PeriodicTimer(_period);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessExpiredReservationsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while processing expired reservations.");
            }
        }

        _logger.LogInformation("ReservationExpirationWorker is stopping.");
    }

    /// <summary>
    /// Scans database and processes expired pending reservations via MediatR.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Count of processed expired reservations.</returns>
    public async Task<int> ProcessExpiredReservationsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var expired = await sender.Send(new ExpirePendingReservationsCommand(), cancellationToken);
        await sender.Send(new ExpirePendingSubscriptionsCommand(), cancellationToken);
        await sender.Send(new HoldUpcomingReservationsCommand(), cancellationToken);
        return expired;
    }
}
