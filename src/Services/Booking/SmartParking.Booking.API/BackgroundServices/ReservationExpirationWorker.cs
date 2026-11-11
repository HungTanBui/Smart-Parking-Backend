using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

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
    /// Scans database and processes expired pending reservations.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Count of processed expired reservations.</returns>
    public async Task<int> ProcessExpiredReservationsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var reservationRepository = scope.ServiceProvider.GetRequiredService<IReservationRepository>();
        var parkingSlotGateway = scope.ServiceProvider.GetRequiredService<IParkingSlotGateway>();
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentStatusClient>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();

        var now = DateTime.UtcNow;
        var expiredList = await reservationRepository.GetExpiredPendingReservationsAsync(now, limit: 50, cancellationToken);

        if (expiredList.Count == 0)
        {
            return 0;
        }

        _logger.LogInformation("Found {Count} expired pending reservations to process.", expiredList.Count);

        var paymentDown = false;
        var notifications = new List<NotificationMessage>();

        foreach (var reservation in expiredList)
        {
            PaymentStatusInfo? payment = null;
            if (!paymentDown)
            {
                try
                {
                    payment = await payments.GetLatestForReservationAsync(reservation.Id, cancellationToken);
                }
                catch (ServiceUnavailableException)
                {
                    paymentDown = true;
                }
            }

            if (paymentDown)
            {
                if (now < reservation.HoldExpiresAt.AddMinutes(PaymentOutageGraceMinutes))
                {
                    continue;
                }
                _logger.LogWarning("Reservation {ReservationId} expired while Payment was unreachable; check for refund", reservation.Id);
            }
            else if (payment is { IsCompleted: true } && payment.Amount == reservation.TotalAmount)
            {
                // Paid in full: check if slot was not rebooked
                var hasOverlap = await reservationRepository.HasOverlappingReservationAsync(
                    reservation.SlotId, reservation.StartTime, reservation.EndTime, cancellationToken);

                if (!hasOverlap)
                {
                    reservation.MarkAsConfirmed();
                    reservationRepository.Update(reservation);
                    await parkingSlotGateway.HoldSlotAsync(
                        reservation.SlotId,
                        reservation.Id,
                        reservation.EndTime,
                        reservation.UserId,
                        reservation.PlateNumber,
                        cancellationToken);

                    notifications.Add(ReservationNotifications.Confirmed(reservation));
                    continue;
                }

                _logger.LogWarning("Reservation {ReservationId} paid after hold lapsed and slot is booked by someone else; refund needed", reservation.Id);
            }

            reservation.MarkAsExpired();
            reservationRepository.Update(reservation);
            notifications.Add(ReservationNotifications.Expired(reservation));

            // Release slot hold in Parking service
            await parkingSlotGateway.ReleaseSlotHoldAsync(reservation.SlotId, reservation.Id, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var message in notifications)
        {
            await sender.SendAsync(message, cancellationToken);
        }

        _logger.LogInformation("Processed and finalized {Count} expired reservations.", expiredList.Count);
        return expiredList.Count;
    }
}
