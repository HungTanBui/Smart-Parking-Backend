namespace SmartParking.Booking.Application.Interfaces;

public interface ISessionActivityClient
{
    /// <summary>Checks whether the plate is parked in any lot; dependency failures must not permit booking.</summary>
    /// <param name="plateNumber">Vehicle plate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether an active session exists.</returns>
    Task<bool> HasActiveSessionAsync(string plateNumber, CancellationToken cancellationToken = default);

    /// <summary>Checks whether the plate is parked under this booking (checked in with it, possibly on another slot).</summary>
    /// <param name="plateNumber">Vehicle plate.</param>
    /// <param name="reservationId">Booking id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the active session is linked to the booking.</returns>
    Task<bool> IsParkedUnderReservationAsync(string plateNumber, Guid reservationId, CancellationToken cancellationToken = default);
}
