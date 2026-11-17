namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>A confirmed booking the customer prepaid in full, matched to a parking session.</summary>
/// <param name="ReservationId">Booking id.</param>
/// <param name="ReservationCode">Code shown to the customer.</param>
/// <param name="PrepaidAmountVnd">Amount already paid when the booking was confirmed.</param>
/// <param name="SlotId">Originally booked slot, when supplied by Booking.</param>
public sealed record PrepaidBookingInfo(Guid ReservationId, string ReservationCode, long PrepaidAmountVnd, Guid? SlotId = null);

/// <summary>
/// Finds the prepaid booking that covers a parking session, so check-out only charges what is still owed.
/// </summary>
public interface IPrepaidBookingLookup
{
    /// <summary>
    /// Looks up the confirmed booking of <paramref name="plate"/> in <paramref name="parkingLotId"/> around the entry time.
    /// </summary>
    /// <param name="plate">Entry plate of the session.</param>
    /// <param name="parkingLotId">Lot of the session.</param>
    /// <param name="entryTimeUtc">When the vehicle entered (UTC).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The booking, or null when there is none or Booking cannot be reached (the gate must not block).</returns>
    Task<PrepaidBookingInfo?> FindAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells Booking the prepayment was used by a stay, so the booking cannot be deducted again at a later check-out.
    /// </summary>
    /// <param name="reservationId">Booking that was deducted.</param>
    /// <param name="sessionId">Session that consumed it.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the call ends; never throws when Booking is unreachable (the vehicle already left).</returns>
    Task CompleteReservationAsync(Guid reservationId, Guid sessionId, CancellationToken cancellationToken = default);
}

/// <summary>Applies a prepaid booking to the fee computed at the gate.</summary>
public static class PrepaidBookingFee
{
    /// <summary>
    /// Fee still owed after the prepaid amount; never negative (no refund at the gate).
    /// </summary>
    /// <param name="computedFeeVnd">Fee of the stay.</param>
    /// <param name="booking">Prepaid booking, if any.</param>
    /// <returns>The amount to collect.</returns>
    public static long Remaining(long computedFeeVnd, PrepaidBookingInfo? booking) =>
        booking is { PrepaidAmountVnd: > 0 } ? Math.Max(0, computedFeeVnd - booking.PrepaidAmountVnd) : computedFeeVnd;

    /// <summary>
    /// Note stored on the session so staff, receipts and revenue reports can tell the deduction apart from a manual override.
    /// </summary>
    /// <param name="booking">Prepaid booking.</param>
    /// <param name="computedFeeVnd">Fee before the deduction.</param>
    /// <returns>Vietnamese note shown on the session.</returns>
    public static string Note(PrepaidBookingInfo booking, long computedFeeVnd) =>
        $"Đã trừ {Math.Min(booking.PrepaidAmountVnd, computedFeeVnd):N0} ₫ trả trước (đặt chỗ {booking.ReservationCode}); phí theo thời gian đỗ {computedFeeVnd:N0} ₫.";
}
