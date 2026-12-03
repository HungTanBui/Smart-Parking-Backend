namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Active session status snapshot for a normalized vehicle plate returned by batch queries.
/// </summary>
/// <param name="HasActiveSession">Whether an active parking session exists for the plate.</param>
/// <param name="ReservationId">Linked reservation identifier if checked in under a booking.</param>
public sealed record ActiveSessionPlateInfo(bool HasActiveSession, Guid? ReservationId);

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

    /// <summary>
    /// Batch-queries active parking sessions across multiple license plates in a single gRPC roundtrip.
    /// Returns <c>null</c> if batch lookup is not implemented by the active client so callers can fall back cleanly.
    /// </summary>
    /// <param name="plateNumbers">Collection of vehicle license plates to query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary keyed by normalized alphanumeric plate, or <c>null</c> if unsupported.</returns>
    Task<IReadOnlyDictionary<string, ActiveSessionPlateInfo>?> GetActiveSessionsByPlatesAsync(
        IReadOnlyCollection<string> plateNumbers,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, ActiveSessionPlateInfo>?>(null);

    /// <summary>
    /// Best-effort notification to Session Service that a reservation's booked end time was extended.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="newEndTimeUtc">Updated end time in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task UpdateBookedEndTimeAsync(
        Guid reservationId,
        DateTime newEndTimeUtc,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
