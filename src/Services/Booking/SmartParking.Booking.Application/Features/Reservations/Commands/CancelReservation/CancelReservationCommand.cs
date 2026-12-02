using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Booking.Application.Features.Reservations.Common;
using Microsoft.Extensions.Logging;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;

/// <summary>
/// Command to cancel a pending reservation before payment or expiration.
/// The owner, the manager of the reservation's lot and admins may cancel (staff may not, doc Parking/58); anyone
/// else gets 404 so reservation ids cannot be probed.
/// </summary>
/// <param name="ReservationId">Reservation identifier.</param>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="Reason">Optional cancellation reason for audit logging.</param>
public record CancelReservationCommand(
    Guid ReservationId,
    LotCaller Caller,
    string? Reason = null
) : IRequest<ReservationDto>;

/// <summary>
/// Handles reservation cancellation, updating state to Cancelled and releasing the slot hold.
/// </summary>
public class CancelReservationCommandHandler : IRequestHandler<CancelReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly LotAccess _lotAccess;
    private readonly IBookingEventPublisher _events;
    private readonly IPaymentStatusClient? _paymentClient;
    private readonly IAuditTrail? _auditTrail;
    private readonly IReservationExtensionRepository? _extensionRepository;
    private readonly ILogger<CancelReservationCommandHandler>? _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="CancelReservationCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="notifications">Notification sender.</param>
    /// <param name="lotAccess">Per-lot permission checks.</param>
    /// <param name="events">Integration event publisher for outbox refund events.</param>
    /// <param name="paymentClient">Optional synchronous Payment gRPC settlement client.</param>
    /// <param name="auditTrail">Optional audit trail service for recording administrative actions.</param>
    public CancelReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        LotAccess lotAccess,
        IBookingEventPublisher events,
        IPaymentStatusClient? paymentClient = null,
        IAuditTrail? auditTrail = null,
        IReservationExtensionRepository? extensionRepository = null,
        ILogger<CancelReservationCommandHandler>? logger = null)
    {
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _lotAccess = lotAccess;
        _events = events;
        _paymentClient = paymentClient;
        _auditTrail = auditTrail;
        _extensionRepository = extensionRepository;
        _logger = logger;
    }

    /// <summary>
    /// Executes the cancellation logic, commits state changes, triggers deposit settlement, and returns updated reservation details.
    /// </summary>
    /// <param name="request">The cancel command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Cancelled reservation DTO including synchronous refund outcome when settled.</returns>
    public async Task<ReservationDto> Handle(CancelReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null ||
            (reservation.UserId != request.Caller.UserId &&
             !await _lotAccess.CanManageAsync(request.Caller, reservation.ParkingLotId, cancellationToken)))
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        if (reservation.Status is not (ReservationStatus.Pending or ReservationStatus.Confirmed))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_CANNOT_BE_CANCELLED, ErrorCodes.CODE_RESERVATION_CANNOT_BE_CANCELLED);
        }

        var now = DateTime.UtcNow;
        if (reservation.Status == ReservationStatus.Confirmed && now >= reservation.StartTime)
        {
            // Once the window has started the slot may already be in use; a cancel cannot give anything back.
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_ALREADY_STARTED, ErrorCodes.CODE_RESERVATION_ALREADY_STARTED);
        }

        var refundPercent = RefundPercent(reservation, request.Caller, now);
        if (reservation.Status == ReservationStatus.Confirmed && reservation.UserId == request.Caller.UserId
            && now >= reservation.StartTime.AddMinutes(-CheckInWindowMinutes))
        {
            // The car may already be checked in against this booking (check-in matches it 15 minutes early).
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_IN_CHECKIN_WINDOW, ErrorCodes.CODE_RESERVATION_ALREADY_STARTED);
        }

        var previousStatus = reservation.Status;
        var previousRefundPercent = reservation.CancellationRefundPercent;
        var cancelReason = $"lượt đặt {reservation.ReservationCode} đã bị huỷ";
        reservation.MarkAsCancelled(refundPercent);
        _reservationRepository.Update(reservation);

        // A paid-but-unconfirmed extension becomes Paid here so the refund includes it; unpaid ones stop being payable.
        await UnpaidExtensionSettler.TrySettleAsync(
            _extensionRepository, _paymentClient, reservation.Id, now, _logger, cancellationToken);

        // Release slot in Parking service
        await _parkingSlotGateway.ReleaseSlotHoldAsync(reservation.SlotId, reservation.Id, cancellationToken);

        // The driver may have paid on the gateway while the booking was being cancelled (BUG-02); Payment refunds
        // whatever completed deposit exists and does nothing when none does.
        await _events.RequestRefundAsync(reservation.Id, refundPercent, cancelReason, cancellationToken);

        if (reservation.UserId != request.Caller.UserId)
        {
            _auditTrail?.Record(new AuditEntry(
                AuditModules.Booking,
                AuditActions.ReservationCancelOnBehalf,
                "Reservation",
                reservation.Id.ToString())
            {
                LotId = reservation.ParkingLotId,
                Reason = request.Reason,
                Before = new { status = previousStatus.ToString(), refundPercent = previousRefundPercent },
                After = new { status = reservation.Status.ToString(), refundPercent = reservation.CancellationRefundPercent }
            });
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Settle deposits synchronously AFTER SaveChanges so Payment sees the committed Cancelled state + refund percent
        // even when MessageBroker:Provider is InMemory in local host runs.
        DepositSettlementResult? settlement = null;
        if (_paymentClient != null)
        {
            settlement = await _paymentClient.SettleReservationDepositsAsync(
                reservation.Id,
                refundPercent,
                cancelReason,
                cancellationToken);
        }

        await _notifications.SendAsync(ReservationNotifications.Cancelled(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation) with
        {
            RefundAmount = settlement?.RefundedAmount,
            RefundChannel = settlement?.RefundChannel
        };
    }

    /// <summary>How early check-in may match a booking; also when a driver can no longer cancel it.</summary>
    public const int CheckInWindowMinutes = 15;

    /// <summary>
    /// Owner rule (15/11): a driver cancelling a paid booking more than 1 hour before it starts gets 100% back,
    /// later gets 0%. Money paid for a still-Pending booking, or a cancel by the lot (staff, manager, admin),
    /// is always returned in full because the driver did not receive the booking.
    /// </summary>
    private static int RefundPercent(Domain.Entities.Reservation reservation, LotCaller caller, DateTime nowUtc)
    {
        var cancelledByDriver = reservation.UserId == caller.UserId;
        if (reservation.Status != ReservationStatus.Confirmed || !cancelledByDriver)
        {
            return 100;
        }

        return reservation.StartTime - nowUtc > TimeSpan.FromHours(1) ? 100 : 0;
    }
}
