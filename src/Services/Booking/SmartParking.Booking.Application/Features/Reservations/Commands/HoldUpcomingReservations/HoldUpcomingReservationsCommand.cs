using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.HoldUpcomingReservations;

/// <summary>
/// Places the Parking hold for paid bookings that start within the hold window (B-01).
/// </summary>
public record HoldUpcomingReservationsCommand : IRequest<int>;

/// <summary>
/// Handles <see cref="HoldUpcomingReservationsCommand"/>. Runs every worker tick; holding an already held slot
/// for the same reservation is harmless, so a missed tick only delays the hold.
/// </summary>
public class HoldUpcomingReservationsHandler(
    IReservationRepository reservationRepository,
    IParkingSlotGateway parkingSlotGateway,
    ILogger<HoldUpcomingReservationsHandler> logger) : IRequestHandler<HoldUpcomingReservationsCommand, int>
{
    /// <summary>How long before start a paid booking takes its slot.</summary>
    public const int LeadMinutes = 15;

    /// <inheritdoc />
    public async Task<int> Handle(HoldUpcomingReservationsCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var upcoming = await reservationRepository.GetConfirmedStartingBetweenAsync(now, now.AddMinutes(LeadMinutes), cancellationToken: cancellationToken);
        var held = 0;
        foreach (var reservation in upcoming)
        {
            var result = await parkingSlotGateway.HoldSlotAsync(
                reservation.SlotId, reservation.Id, reservation.EndTime, reservation.UserId, reservation.PlateNumber, cancellationToken);
            if (result.Success)
            {
                held++;
            }
            else
            {
                // The slot is still taken (a stay ran over); staff see the booking in the lookup and reassign.
                logger.LogWarning("Could not hold slot {SlotCode} for upcoming reservation {ReservationId}: {Reason}",
                    reservation.SlotCode, reservation.Id, result.Message);
            }
        }

        return held;
    }
}
