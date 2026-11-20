using System.Globalization;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>A confirmed booking the customer prepaid in full, matched to a parking session.</summary>
/// <param name="ReservationId">Booking id.</param>
/// <param name="ReservationCode">Code shown to the customer.</param>
/// <param name="PrepaidAmountVnd">Amount already paid when the booking was confirmed.</param>
/// <param name="SlotId">Originally booked slot, when supplied by Booking.</param>
/// <param name="IsMonthly">A monthly pass: it covers every stay until <paramref name="ValidUntilUtc"/> and is never used up.</param>
/// <param name="ValidUntilUtc">End of the booking (UTC), when supplied by Booking.</param>
/// <param name="SlotCode">Booked slot code, when supplied by Booking; the gate parks the vehicle there.</param>
public sealed record PrepaidBookingInfo(
    Guid ReservationId,
    string ReservationCode,
    long PrepaidAmountVnd,
    Guid? SlotId = null,
    bool IsMonthly = false,
    DateTime? ValidUntilUtc = null,
    string? SlotCode = null);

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

    /// <summary>
    /// Why <paramref name="plate"/> has no booking to enter <paramref name="parkingLotId"/> with now, for the gate staff
    /// (another lot, too early, already used, ended, not paid). Asked only after <see cref="FindAsync"/> found nothing.
    /// </summary>
    /// <param name="plate">Plate read at the gate.</param>
    /// <param name="parkingLotId">Lot of the gate.</param>
    /// <param name="atUtc">Arrival time (UTC).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The Vietnamese reason, or null when the plate simply has no booking or Booking cannot be reached.</returns>
    Task<string?> ExplainNoBookingAsync(string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken = default);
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

/// <summary>Fee and note of a stay covered by a monthly pass (US-5.1).</summary>
public static class MonthlyPassFee
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>
    /// Fee owed for a stay of a pass holder: nothing while the pass is in force, the normal fee for the time after it ends.
    /// </summary>
    /// <param name="entryUtc">Entry time (UTC).</param>
    /// <param name="exitUtc">Exit time (UTC).</param>
    /// <param name="pass">The monthly pass.</param>
    /// <param name="pricing">The session's pricing.</param>
    /// <returns>The amount to collect (VND).</returns>
    public static long Owed(DateTime entryUtc, DateTime exitUtc, PrepaidBookingInfo pass, SessionPricingSnapshot pricing)
    {
        if (pass.ValidUntilUtc is not { } until || exitUtc <= until)
        {
            return 0;
        }

        return SessionFeeCalculator.Calculate(until > entryUtc ? until : entryUtc, exitUtc, pricing).FeeVnd;
    }

    /// <summary>
    /// Note stored on the session so staff and receipts show the stay was covered by the pass.
    /// </summary>
    /// <param name="pass">The monthly pass.</param>
    /// <param name="computedFeeVnd">Hourly fee of the whole stay.</param>
    /// <param name="owedVnd">Fee collected.</param>
    /// <returns>Vietnamese note shown on the session.</returns>
    public static string Note(PrepaidBookingInfo pass, long computedFeeVnd, long owedVnd)
    {
        var until = pass.ValidUntilUtc is { } u
            ? DateTime.SpecifyKind(u, DateTimeKind.Utc).Add(VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)
            : null;
        return owedVnd > 0
            ? $"Vé tháng {pass.ReservationCode} hết hạn lúc {until}: thu {owedVnd:N0} ₫ cho phần gửi sau khi hết hạn (phí theo giờ cả lượt {computedFeeVnd:N0} ₫)."
            : $"Vé tháng {pass.ReservationCode}{(until != null ? $" (hạn đến {until})" : string.Empty)}: miễn phí lượt gửi này (phí theo giờ {computedFeeVnd:N0} ₫).";
    }
}
