using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Services;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationPayment;

/// <summary>
/// Confirms a pending reservation once Payment Service reports a completed payment for its full amount.
/// </summary>
/// <param name="ReservationId">The reservation ID.</param>
/// <param name="UserId">ID of the user confirming payment.</param>
public record ConfirmReservationPaymentCommand(Guid ReservationId, Guid UserId) : IRequest<ReservationDto>;

/// <summary>
/// Handles payment confirmation for a reservation.
/// </summary>
public class ConfirmReservationPaymentCommandHandler : IRequestHandler<ConfirmReservationPaymentCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IPaymentStatusClient _payments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ConfirmReservationPaymentCommandHandler> _logger;
    private readonly INotificationSender _notifications;
    private readonly IBookingEventPublisher _events;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfirmReservationPaymentCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    /// <param name="payments">Payment service client.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="notifications">Notification sender.</param>
    /// <param name="events">Booking integration event publisher.</param>
    public ConfirmReservationPaymentCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IPaymentStatusClient payments,
        IUnitOfWork unitOfWork,
        ILogger<ConfirmReservationPaymentCommandHandler> logger,
        INotificationSender notifications,
        IBookingEventPublisher events)
    {
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _payments = payments;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _notifications = notifications;
        _events = events;
    }

    /// <summary>
    /// Confirms the reservation when Payment reports it paid in full, updating Parking hold and notifying the user.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Resulting reservation DTO.</returns>
    public async Task<ReservationDto> Handle(ConfirmReservationPaymentCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null || reservation.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        if (reservation.Status == ReservationStatus.Confirmed)
        {
            return ReservationDto.FromEntity(reservation);
        }

        if (reservation.Status is not (ReservationStatus.Pending or ReservationStatus.Expired))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING);
        }

        var payment = await _payments.GetLatestForReservationAsync(reservation.Id, cancellationToken);
        var paidInFull = payment is { IsCompleted: true }
            && (string.IsNullOrWhiteSpace(payment.PaymentType) || string.Equals(payment.PaymentType, "BookingDeposit", StringComparison.OrdinalIgnoreCase))
            && payment.Amount == reservation.TotalAmount;

        if (reservation.Status == ReservationStatus.Expired)
        {
            if (paidInFull)
            {
                _logger.LogWarning("Reservation {ReservationId} was paid after its hold expired; refund requested", reservation.Id);
                await RequestRefundAsync(reservation, "lượt giữ chỗ đã hết hạn trước khi nhận được tiền", cancellationToken);
                throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_EXPIRED_PAID, ErrorCodes.CODE_RESERVATION_EXPIRED_PAID);
            }
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING);
        }

        if (payment != null && payment.IsCompleted && payment.Amount != reservation.TotalAmount)
        {
            _logger.LogWarning("Reservation {ReservationId} paid {Paid} VND but costs {Total} VND", reservation.Id, payment.Amount, reservation.TotalAmount);
        }

        var verifiedPaymentId = PaymentEvidenceVerifier.VerifyCompletedPayment(payment, reservation.TotalAmount, "BookingDeposit");

        // If hold has lapsed, check if someone else booked an overlapping window
        if (reservation.HoldExpiresAt <= DateTime.UtcNow &&
            await _reservationRepository.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, cancellationToken))
        {
            _logger.LogWarning("Reservation {ReservationId} was paid after hold lapsed and slot is re-booked; refund requested", reservation.Id);
            await RequestRefundAsync(reservation, "ô đã được người khác đặt khi tiền về", cancellationToken);
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_EXPIRED_PAID, ErrorCodes.CODE_RESERVATION_EXPIRED_PAID);
        }

        reservation.MarkAsConfirmed(verifiedPaymentId);
        _reservationRepository.Update(reservation);

        // Hold in Parking until EndTime only when the window is about to start; a later booking is held
        // shortly before its start by HoldUpcomingReservations, so the slot stays usable until then (B-01).
        if (reservation.StartTime <= DateTime.UtcNow.AddMinutes(15))
        await _parkingSlotGateway.HoldSlotAsync(
            reservation.SlotId,
            reservation.Id,
            reservation.EndTime,
            reservation.UserId,
            reservation.PlateNumber,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _notifications.SendAsync(ReservationNotifications.Confirmed(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation);
    }

    /// <summary>
    /// Requests a 100% deposit refund via outbox event and synchronous Payment gRPC fallback.
    /// </summary>
    /// <param name="reservation">Target reservation.</param>
    /// <param name="reason">Short refund reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task RequestRefundAsync(Reservation reservation, string reason, CancellationToken cancellationToken)
    {
        var fullReason = $"{reason} ({reservation.ReservationCode})";
        await _events.RequestRefundAsync(reservation.Id, 100, fullReason, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (_payments != null)
        {
            await _payments.SettleReservationDepositsAsync(reservation.Id, 100, fullReason, cancellationToken);
        }
    }
}
