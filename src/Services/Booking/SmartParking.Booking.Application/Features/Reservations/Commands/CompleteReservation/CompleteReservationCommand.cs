using SmartParking.Booking.Application.Interfaces;
using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Application.Features.Reservations.Common;
using Microsoft.Extensions.Logging;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.CompleteReservation;

/// <summary>
/// Marks a prepaid reservation as used after the first check-out that consumed it (F2).
/// </summary>
/// <param name="ReservationId">Reservation consumed at check-out.</param>
public record CompleteReservationCommand(Guid ReservationId) : IRequest<bool>;

/// <summary>
/// Handles <see cref="CompleteReservationCommand"/>. Idempotent: completing an already completed reservation is a no-op.
/// A monthly pass that has not ended is left Confirmed: it covers every stay until its end time (US-5.1).
/// </summary>
public class CompleteReservationCommandHandler(
    IReservationRepository reservationRepository,
    IParkingSlotGateway parkingSlotGateway,
    IUnitOfWork unitOfWork,
    IMonthlySubscriptionRepository? subscriptionRepository = null,
    IReservationExtensionRepository? extensionRepository = null,
    IPaymentStatusClient? payments = null,
    ILogger<CompleteReservationCommandHandler>? logger = null) : IRequestHandler<CompleteReservationCommand, bool>
{
    /// <summary>
    /// Completes a paid hourly reservation upon check-out and releases its hold, while leaving active monthly
    /// passes and monthly subscription contracts untouched so they remain valid through their coverage period.
    /// </summary>
    /// <param name="request">Command containing the reservation or subscription identifier consumed at check-out.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns><c>true</c> when the reservation is completed or intentionally preserved.</returns>
    public async Task<bool> Handle(CompleteReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            if (subscriptionRepository != null &&
                await subscriptionRepository.GetByIdAsync(request.ReservationId, cancellationToken) != null)
            {
                // Monthly subscriptions cover repeated stays until expiry and must never be marked completed or released here.
                return true;
            }

            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        if (reservation.Status == ReservationStatus.Completed)
        {
            // Session retries after a timeout; the first call already did the work.
            return true;
        }

        if (reservation.Status != ReservationStatus.Confirmed)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING);
        }

        if (reservation.BookingType == BookingType.Monthly && reservation.EndTime > DateTime.UtcNow)
        {
            // Session should not ask for a pass in force; refusing quietly keeps the pass and its slot hold.
            return true;
        }

        // After check-out an unpaid extension must not stay payable by wallet; the gate already billed its time.
        await UnpaidExtensionSettler.TrySettleAsync(
            extensionRepository, payments, reservation.Id, DateTime.UtcNow, logger, cancellationToken);
        reservation.MarkAsCompleted();
        reservationRepository.Update(reservation);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // The car has left; without this Parking keeps the slot Reserved until the booking's end time.
        await parkingSlotGateway.ReleaseSlotHoldAsync(reservation.SlotId, reservation.Id, cancellationToken);
        return true;
    }
}
