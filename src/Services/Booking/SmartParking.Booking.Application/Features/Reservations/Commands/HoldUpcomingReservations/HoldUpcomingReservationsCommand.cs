using SmartParking.Booking.Application.Common;
using SmartParking.Booking.Application.Common.Exceptions;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.HoldUpcomingReservations;

/// <summary>
/// Places the Parking hold for paid bookings that start within the hold window (B-01). If the booked slot is still
/// taken, the booking moves to another free slot of the lot and the driver is told; with no free slot the driver is
/// told to see staff. A paid driver never loses the place silently.
/// </summary>
public record HoldUpcomingReservationsCommand : IRequest<int>;

/// <summary>
/// Handles <see cref="HoldUpcomingReservationsCommand"/>. Runs every worker tick; holding an already held slot
/// for the same reservation is harmless, so a missed tick only delays the hold.
/// </summary>
public class HoldUpcomingReservationsHandler(
    IReservationRepository reservationRepository,
    IParkingSlotGateway parkingSlotGateway,
    IUnitOfWork unitOfWork,
    INotificationSender notifications,
    ILogger<HoldUpcomingReservationsHandler> logger,
    ISessionActivityClient sessionActivity) : IRequestHandler<HoldUpcomingReservationsCommand, int>
{
    /// <summary>How long before start a paid booking takes its slot.</summary>
    public const int LeadMinutes = 15;

    /// <inheritdoc />
    public async Task<int> Handle(HoldUpcomingReservationsCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var upcoming = await reservationRepository.GetConfirmedStartingBetweenAsync(now, now.AddMinutes(LeadMinutes), cancellationToken: cancellationToken);
        var held = 0;
        foreach (var candidate in upcoming)
        {
            // Re-read tracked: the booking may have been cancelled or completed since the list was taken.
            var reservation = await reservationRepository.GetByIdAsync(candidate.Id, cancellationToken);
            if (reservation is not { Status: ReservationStatus.Confirmed })
            {
                continue;
            }

            // Check-in may have used another slot; never recreate its old hold on the next worker tick.
            // Only a session checked in under this booking frees its hold; an earlier, unrelated visit must not.
            bool parkedUnderBooking;
            try
            {
                parkedUnderBooking = await sessionActivity.IsParkedUnderReservationAsync(reservation.PlateNumber, reservation.Id, cancellationToken);
            }
            catch (ServiceUnavailableException ex)
            {
                // Holding is what protects paid bookings; a Session outage must not stop it (fail open here).
                logger.LogWarning(ex, "Session check skipped for reservation {ReservationId}; holding as usual.", reservation.Id);
                parkedUnderBooking = false;
            }

            if (parkedUnderBooking)
            {
                await parkingSlotGateway.ReleaseSlotHoldForPlateAsync(reservation.SlotId, reservation.Id, reservation.PlateNumber, cancellationToken);
                continue;
            }

            if (await HoldAsync(reservation, cancellationToken))
            {
                held++;
                continue;
            }

            if (await MoveToFreeSlotAsync(reservation, cancellationToken))
            {
                held++;
                continue;
            }

            logger.LogError("No free slot for paid reservation {ReservationId} at lot {LotId}; driver told to see staff",
                reservation.Id, reservation.ParkingLotId);
            // The notification dedup key keeps this to one message per booking.
            await notifications.SendAsync(ReservationNotifications.SlotUnavailable(reservation), cancellationToken);
        }

        return held;
    }

    private async Task<bool> HoldAsync(Reservation reservation, CancellationToken cancellationToken)
    {
        var result = await parkingSlotGateway.HoldSlotAsync(
            reservation.SlotId, reservation.Id, reservation.EndTime, reservation.UserId, reservation.PlateNumber, cancellationToken);
        return result.Success;
    }

    /// <summary>
    /// Reassigns a confirmed reservation whose original slot is still busy to a free, vehicle-compatible slot
    /// in the same lot and notifies the customer.
    /// </summary>
    /// <param name="reservation">Confirmed reservation requiring reassignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if a compatible slot was held and persisted; otherwise <c>false</c>.</returns>
    private async Task<bool> MoveToFreeSlotAsync(Reservation reservation, CancellationToken cancellationToken)
    {
        var slots = await parkingSlotGateway.GetSlotsOfLotAsync(reservation.ParkingLotId, null, cancellationToken);
        var busy = await reservationRepository.GetBusySlotIdsAsync(reservation.ParkingLotId, reservation.StartTime, reservation.EndTime, cancellationToken);
        var isMonthly = reservation.BookingType == BookingType.Monthly;
        var free = slots
            .Where(s => s.SlotId != reservation.SlotId && !busy.Contains(s.SlotId) && s.IsActive
                        && string.Equals(s.CurrentStatus, "Available", StringComparison.OrdinalIgnoreCase)
                        && SlotBookingEligibility.IsCompatibleForAutoAssign(s.VehicleType, reservation.VehicleType, isMonthly))
            .OrderBy(s => SlotBookingEligibility.AutoAssignPriority(s.VehicleType, reservation.VehicleType))
            .ThenBy(s => s.FloorNumber)
            .ThenBy(s => s.SlotCode, StringComparer.Ordinal);

        foreach (var slot in free)
        {
            var previous = reservation.SlotCode;
            var hold = await parkingSlotGateway.HoldSlotAsync(
                slot.SlotId, reservation.Id, reservation.EndTime, reservation.UserId, reservation.PlateNumber, cancellationToken);
            if (!hold.Success)
            {
                continue;
            }

            reservation.ReassignSlot(slot.SlotId, slot.SlotCode, slot.FloorId, slot.ZoneId);
            reservationRepository.Update(reservation);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogWarning("Reservation {ReservationId} moved from {Old} to {New}: booked slot still taken at hold time",
                reservation.Id, previous, slot.SlotCode);
            await notifications.SendAsync(ReservationNotifications.SlotChanged(reservation, previous), cancellationToken);
            return true;
        }

        return false;
    }
}
