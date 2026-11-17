using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;

/// <summary>
/// Scans and expires pending reservations whose hold has elapsed, releasing slot holds in Parking.
/// </summary>
/// <param name="UserId">When set, only that user's lapsed holds are processed (inline from a new booking).</param>
public sealed record ExpirePendingReservationsCommand(Guid? UserId = null) : IRequest<int>;

/// <summary>
/// Handles expiring pending reservations and confirming late-paid holds when the slot is still free.
/// </summary>
public sealed class ExpirePendingReservationsHandler : IRequestHandler<ExpirePendingReservationsCommand, int>
{
    /// <summary>
    /// How long past the hold a reservation stays pending while Payment cannot be reached.
    /// </summary>
    public const int PaymentOutageGraceMinutes = 15;

    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IPaymentStatusClient _payments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _sender;
    private readonly ILogger<ExpirePendingReservationsHandler> _logger;
    private readonly IBookingEventPublisher? _events;

    public ExpirePendingReservationsHandler(
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IPaymentStatusClient payments,
        IUnitOfWork unitOfWork,
        INotificationSender sender,
        ILogger<ExpirePendingReservationsHandler> logger,
        IBookingEventPublisher? events = null)
    {
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _payments = payments;
        _unitOfWork = unitOfWork;
        _sender = sender;
        _logger = logger;
        _events = events;
    }

    public async Task<int> Handle(ExpirePendingReservationsCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var expiredList = request.UserId is { } userId
            ? await _reservationRepository.GetLapsedPendingByUserIdAsync(userId, now, cancellationToken)
            : await _reservationRepository.GetExpiredPendingReservationsAsync(now, limit: 50, cancellationToken);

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
                    payment = await _payments.GetLatestForReservationAsync(reservation.Id, cancellationToken);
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
                var hasOverlap = await _reservationRepository.HasOverlappingReservationAsync(
                    reservation.SlotId, reservation.StartTime, reservation.EndTime, cancellationToken);

                if (!hasOverlap)
                {
                    reservation.MarkAsConfirmed();
                    _reservationRepository.Update(reservation);
                    // Same rule as at confirm time (B-01): a later booking is held shortly before it starts.
                    if (reservation.StartTime <= now.AddMinutes(15))
                    await _parkingSlotGateway.HoldSlotAsync(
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
            _reservationRepository.Update(reservation);
            notifications.Add(ReservationNotifications.Expired(reservation));

            // Money that arrived while the booking was still Pending is only refundable once it is Expired;
            // Payment does nothing when no deposit completed. Published before SaveChanges for the outbox.
            if (_events != null)
            {
                await _events.RequestRefundAsync(reservation.Id, 100, $"lượt giữ chỗ {reservation.ReservationCode} đã hết hạn", cancellationToken);
            }

            // Release slot hold in Parking service
            await _parkingSlotGateway.ReleaseSlotHoldAsync(reservation.SlotId, reservation.Id, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var message in notifications)
        {
            await _sender.SendAsync(message, cancellationToken);
        }

        _logger.LogInformation("Processed and finalized {Count} expired reservations.", expiredList.Count);
        return expiredList.Count;
    }
}

