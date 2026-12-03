namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Live slot-bound reservation snapshot received from Booking Service for dashboard status reconciliation.
/// </summary>
/// <param name="SlotId">The parking slot ID reserved or scheduled for this booking.</param>
/// <param name="Status">Booking status (e.g. Confirmed, Pending).</param>
/// <param name="StartTimeUtc">Booking window start in UTC.</param>
/// <param name="EndTimeUtc">Booking window end in UTC.</param>
/// <param name="HoldExpiresAtUtc">Hold expiration timestamp in UTC (relevant for Pending bookings).</param>
public sealed record LiveSlotBookingSnapshot(
    Guid SlotId,
    string Status,
    DateTime StartTimeUtc,
    DateTime EndTimeUtc,
    DateTime HoldExpiresAtUtc);

/// <summary>
/// Gateway to Booking Service for live lot booking snapshots.
/// </summary>
public interface ILotBookingSnapshotGateway
{
    /// <summary>
    /// Fetches live Confirmed and unexpired Pending slot bookings for a parking lot at <paramref name="asOfUtc"/>.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="asOfUtc">Evaluation UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Live booking snapshots; returns empty when Booking Service cannot be reached or no bookings apply.</returns>
    Task<IReadOnlyList<LiveSlotBookingSnapshot>> GetLiveSlotBookingsAsync(
        Guid parkingLotId,
        DateTime asOfUtc,
        CancellationToken cancellationToken = default);
}
