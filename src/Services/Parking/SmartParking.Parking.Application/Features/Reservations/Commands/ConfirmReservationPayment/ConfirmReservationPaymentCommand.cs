using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;

/// <summary>
/// Confirms a pending reservation once Payment Service reports a completed payment for its full amount.
/// The client only says "check now"; it never states that it paid. Calling it again after success returns the
/// confirmed reservation unchanged.
/// </summary>
public record ConfirmReservationPaymentCommand(Guid ReservationId, Guid UserId) : IRequest<ReservationDto>;

public class ConfirmReservationPaymentCommandHandler : IRequestHandler<ConfirmReservationPaymentCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IPaymentStatusClient _payments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ConfirmReservationPaymentCommandHandler> _logger;
    private readonly INotificationSender _notifications;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="reservationRepository">Reservations.</param>
    /// <param name="slotRepository">Slots.</param>
    /// <param name="payments">Payment Service client.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="notifications">Best-effort notification sender, called after commit.</param>
    public ConfirmReservationPaymentCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        IPaymentStatusClient payments,
        IUnitOfWork unitOfWork,
        ILogger<ConfirmReservationPaymentCommandHandler> logger,
        INotificationSender notifications)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _payments = payments;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _notifications = notifications;
    }

    /// <summary>
    /// Confirms the reservation when Payment reports it paid in full, then notifies the owner.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resulting DTO.</returns>
    public async Task<ReservationDto> Handle(ConfirmReservationPaymentCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        // Someone else's reservation answers like a missing one, so ids cannot be probed.
        if (reservation == null || reservation.UserId != request.UserId)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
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
        var paidInFull = PaymentCheck.IsPaidInFull(payment, reservation);

        if (reservation.Status == ReservationStatus.Expired)
        {
            if (paidInFull)
            {
                _logger.LogWarning("Reservation {ReservationId} was paid after its hold expired; refund needed", reservation.Id);
                throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_EXPIRED_PAID, ErrorCodes.CODE_RESERVATION_EXPIRED_PAID);
            }
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING);
        }

        if (payment == null || !payment.IsCompleted)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_NOT_COMPLETED, ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
        }
        if (!paidInFull)
        {
            _logger.LogWarning("Reservation {ReservationId} paid {Paid} VND but costs {Total} VND", reservation.Id, payment.Amount, reservation.TotalAmount);
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_AMOUNT_MISMATCH, ErrorCodes.CODE_PAYMENT_AMOUNT_MISMATCH);
        }

        if (!await PaymentCheck.TryConfirmAsync(reservation, _reservationRepository, _slotRepository, cancellationToken))
        {
            _logger.LogWarning("Reservation {ReservationId} was paid after its hold lapsed and the slot is now booked by someone else; refund needed", reservation.Id);
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_EXPIRED_PAID, ErrorCodes.CODE_RESERVATION_EXPIRED_PAID);
        }
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        // Only this path changes Pending to Confirmed; the already-confirmed early return sends nothing.
        await _notifications.SendAsync(ReservationNotifications.Confirmed(reservation), cancellationToken);
        return ReservationDto.FromEntity(reservation);
    }
}

/// <summary>Shared by the confirm endpoint and the hold-expiry worker so both apply the same rule.</summary>
public static class PaymentCheck
{
    public static bool IsPaidInFull(PaymentStatusInfo? payment, Reservation reservation) =>
        payment is { IsCompleted: true } && payment.Amount == reservation.TotalAmount;

    /// <summary>
    /// Marks the reservation confirmed; a slot it already holds stays held until the booking ends.
    /// Returns false, changing nothing, when the hold has lapsed and someone else has since booked an overlapping
    /// window on the slot: confirming then would double-book it, so the payment goes to refund instead.
    /// </summary>
    public static async Task<bool> TryConfirmAsync(Reservation reservation, IReservationRepository reservations, IParkingSlotRepository slots, CancellationToken cancellationToken)
    {
        // A lapsed hold no longer counts in the overlap check, so this finds only other people's bookings.
        if (reservation.HoldExpiresAt <= DateTime.UtcNow &&
            await reservations.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, cancellationToken))
        {
            return false;
        }

        var slot = await slots.GetByIdAsync(reservation.SlotId, cancellationToken);
        var startsSoon = SlotAvailability.StartsSoon(reservation.StartTime, DateTime.UtcNow);
        var heldByThisBooking = slot != null && (SlotAvailability.IsHeldBy(slot, reservation) || startsSoon);

        reservation.MarkAsConfirmed();
        reservations.Update(reservation);

        if (heldByThisBooking && slot != null)
        {
            slot.MarkAsReserved(reservation.UserId, reservation.PlateNumber, reservation.EndTime);
            await slots.UpdateAsync(slot, cancellationToken);
        }
        return true;
    }
}
