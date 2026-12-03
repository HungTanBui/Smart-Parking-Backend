using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Services;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;

/// <summary>
/// Command to confirm payment for a pending reservation.
/// Only Payment triggers it: gRPC ConfirmBooking after wallet/cash payment, or PaymentSucceededEvent.
/// </summary>
/// <param name="ReservationId">Reservation identifier.</param>
/// <param name="PaidAmount">Amount actually paid when the caller knows it; must equal the reservation total.</param>
/// <param name="PaymentTransactionId">Optional PaymentTransaction identifier for idempotency and verification.</param>
/// <param name="PaymentType">Optional payment category (must be <c>BookingDeposit</c> when specified).</param>
public record ConfirmReservationCommand(
    Guid ReservationId,
    decimal? PaidAmount = null,
    Guid? PaymentTransactionId = null,
    string? PaymentType = null) : IRequest<ReservationDto>;

/// <summary>
/// Handles confirmation of a reservation, verifies payment evidence when Payment client is present,
/// and extends the slot hold until EndTime.
/// </summary>
public class ConfirmReservationCommandHandler : IRequestHandler<ConfirmReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly IPaymentStatusClient? _payments;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfirmReservationCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="notifications">Notification sender.</param>
    /// <param name="payments">Optional Payment service client for verifying recorded payment evidence.</param>
    public ConfirmReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        IPaymentStatusClient? payments = null)
    {
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _payments = payments;
    }

    /// <summary>
    /// Validates payment evidence and confirms the reservation idempotently when the same payment transaction retries,
    /// updating slot reservation in Parking service.
    /// </summary>
    /// <param name="request">The confirm reservation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated reservation DTO.</returns>
    public async Task<ReservationDto> Handle(ConfirmReservationCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        if (reservation.Status == ReservationStatus.Confirmed)
        {
            if (request.PaymentTransactionId.HasValue &&
                reservation.ConfirmedPaymentTransactionId.HasValue &&
                reservation.ConfirmedPaymentTransactionId.Value == request.PaymentTransactionId.Value)
            {
                return ReservationDto.FromEntity(reservation, now);
            }

            throw new BusinessRuleException(
                $"Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending (hiện tại: {reservation.Status}).",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        if (reservation.Status != ReservationStatus.Pending)
        {
            throw new BusinessRuleException(
                $"Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending (hiện tại: {reservation.Status}).",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        if (!string.IsNullOrWhiteSpace(request.PaymentType) &&
            !string.Equals(request.PaymentType, "BookingDeposit", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_NOT_COMPLETED, ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
        }

        // Check-out deducts the full booking total as prepaid, so a short payment must never confirm the booking.
        if (request.PaidAmount.HasValue && request.PaidAmount.Value != reservation.TotalAmount)
        {
            throw new BusinessRuleException(
                $"Số tiền đã thanh toán ({request.PaidAmount.Value:N0} ₫) không khớp với tổng tiền đặt chỗ ({reservation.TotalAmount:N0} ₫).",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        if (reservation.IsHoldExpired(now))
        {
            throw new BusinessRuleException(
                "Lượt đặt chỗ đã quá hạn tạm giữ 15 phút và không thể xác nhận.",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        var verifiedPaymentId = request.PaymentTransactionId;
        if (_payments != null)
        {
            var evidence = request.PaymentTransactionId.HasValue
                ? await _payments.GetPaymentEvidenceAsync(
                    reservation.Id,
                    "BookingDeposit",
                    request.PaymentTransactionId,
                    cancellationToken)
                : await _payments.GetLatestForReservationAsync(reservation.Id, cancellationToken);

            verifiedPaymentId = PaymentEvidenceVerifier.VerifyCompletedPayment(
                evidence,
                reservation.TotalAmount,
                "BookingDeposit",
                request.PaymentTransactionId);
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

        return ReservationDto.FromEntity(reservation, now);
    }
}
