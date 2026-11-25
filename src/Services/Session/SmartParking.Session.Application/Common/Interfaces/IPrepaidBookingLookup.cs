using System.Globalization;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>A confirmed booking the customer prepaid in full, matched to a parking session.</summary>
/// <param name="ReservationId">Booking id.</param>
/// <param name="ReservationCode">Code shown to the customer.</param>
/// <param name="PrepaidAmountVnd">Amount already paid when the booking was confirmed.</param>
/// <param name="SlotId">Originally booked slot, when supplied by Booking.</param>
/// <param name="SlotCode">Originally booked slot code, when supplied by Booking.</param>
/// <param name="BookingType">Booking type ("Hourly" or "Monthly").</param>
/// <param name="StartTimeUtc">Start of the prepaid window, if Booking supplied it.</param>
/// <param name="EndTimeUtc">End of the prepaid window, if Booking supplied it.</param>
/// <param name="SegmentedPricing">Whether Booking priced it with time-segmented peak pricing; false (also from an older
/// Booking) = booked before that rule, so the stay is billed with the old whole-stay rule.</param>
public sealed record PrepaidBookingInfo(
    Guid ReservationId,
    string ReservationCode,
    long PrepaidAmountVnd,
    Guid? SlotId = null,
    string? SlotCode = null,
    string BookingType = "Hourly",
    DateTime? StartTimeUtc = null,
    DateTime? EndTimeUtc = null,
    bool SegmentedPricing = false)
{
    /// <summary>Whether this booking covers repeated stays as a monthly pass.</summary>
    public bool IsMonthly => string.Equals(BookingType, "Monthly", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Pricing the stay must use: a booking made before time-segmented peak pricing keeps the old rule (no peak
    /// schedule, so the booked slot at x1.0 pays no surcharge), otherwise the snapshot as captured.
    /// </summary>
    /// <param name="booking">Matched booking, or null.</param>
    /// <param name="pricing">Snapshot captured at entry.</param>
    /// <returns>The pricing to bill with.</returns>
    public static SessionPricingSnapshot PricingFor(PrepaidBookingInfo? booking, SessionPricingSnapshot pricing) =>
        booking is { SegmentedPricing: false } && pricing.PeakWindows is not null
            ? pricing with { PeakWindows = null, OccupancyMultiplier = null }
            : pricing;
}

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

    /// <summary>Finds a booking at entry or overlapping the stay.</summary>
    /// <param name="plate">Entry plate.</param>
    /// <param name="parkingLotId">Parking lot.</param>
    /// <param name="entryTimeUtc">Stay start in UTC.</param>
    /// <param name="untilUtc">Stay end in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The booking, or null if none exists or Booking is unreachable.</returns>
    Task<PrepaidBookingInfo?> FindForStayAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime untilUtc, CancellationToken cancellationToken = default);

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

internal static class PrepaidBookingLookupExtensions
{
    /// <summary>Finds the booking at entry time and checks it against any reservation already linked to the session.</summary>
    /// <param name="lookup">The optional Booking service client.</param>
    /// <param name="session">The parking session being looked up.</param>
    /// <param name="cancellationToken">Cancellation token for the lookup.</param>
    /// <param name="untilUtc">Optional end of the stay.</param>
    /// <returns>The matching reservation, or null when it cannot be verified.</returns>
    public static async Task<PrepaidBookingInfo?> FindMatchingAsync(
        this IPrepaidBookingLookup? lookup, ParkingSession session, CancellationToken cancellationToken, DateTime? untilUtc = null)
    {
        if (lookup == null)
        {
            return null;
        }

        var booking = session.ReservationId == null && untilUtc.HasValue
            ? await lookup.FindForStayAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, untilUtc.Value, cancellationToken)
            : await lookup.FindAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, cancellationToken);
        return session.ReservationId is { } linkedId && booking?.ReservationId != linkedId ? null : booking;
    }
}

/// <summary>Applies a prepaid booking to the fee computed at the gate.</summary>
public static class PrepaidBookingFee
{
    /// <summary>
    /// Returns zero for a paid stay within its reservation window, otherwise applies the prepaid amount as credit.
    /// </summary>
    /// <param name="computedFeeVnd">Fee of the stay.</param>
    /// <param name="booking">Prepaid booking, if any.</param>
    /// <param name="entryTimeUtc">When the stay began, if known.</param>
    /// <param name="exitTimeUtc">When the stay ended, if known.</param>
    /// <returns>The amount to collect.</returns>
    public static long Remaining(
        long computedFeeVnd, PrepaidBookingInfo? booking, DateTime? entryTimeUtc = null, DateTime? exitTimeUtc = null)
    {
        if (booking is not { PrepaidAmountVnd: > 0 })
        {
            return computedFeeVnd;
        }

        if (booking.StartTimeUtc is { } startsAt && booking.EndTimeUtc is { } endsAt &&
            entryTimeUtc is { } entry && exitTimeUtc is { } exit &&
            startsAt <= entry && entry <= exit && exit <= endsAt)
        {
            return 0;
        }

        return Math.Max(0, computedFeeVnd - booking.PrepaidAmountVnd);
    }

    /// <summary>
    /// Note stored on the session so staff, receipts and revenue reports can tell the deduction apart from a manual override.
    /// </summary>
    /// <param name="booking">Prepaid booking.</param>
    /// <param name="computedFeeVnd">Fee before the deduction.</param>
    /// <param name="remainingFeeVnd">Fee still due after applying the prepaid booking.</param>
    /// <returns>Vietnamese note shown on the session.</returns>
    public static string Note(PrepaidBookingInfo booking, long computedFeeVnd, long remainingFeeVnd) =>
        remainingFeeVnd == 0 && computedFeeVnd > booking.PrepaidAmountVnd
            ? $"Đặt chỗ {booking.ReservationCode} đã thanh toán {booking.PrepaidAmountVnd:N0} ₫ và bao trọn thời gian đỗ."
            : $"Đã trừ {Math.Min(booking.PrepaidAmountVnd, computedFeeVnd):N0} ₫ trả trước (đặt chỗ {booking.ReservationCode}); phí theo thời gian đỗ {computedFeeVnd:N0} ₫.";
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
        if (pass.EndTimeUtc is not { } until || exitUtc <= until)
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
        var until = pass.EndTimeUtc is { } u
            ? DateTime.SpecifyKind(u, DateTimeKind.Utc).Add(VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)
            : null;
        return owedVnd > 0
            ? $"Vé tháng {pass.ReservationCode} hết hạn lúc {until}: thu {owedVnd:N0} ₫ cho phần gửi sau khi hết hạn (phí theo giờ cả lượt {computedFeeVnd:N0} ₫)."
            : $"Vé tháng {pass.ReservationCode}{(until != null ? $" (hạn đến {until})" : string.Empty)}: miễn phí lượt gửi này (phí theo giờ {computedFeeVnd:N0} ₫).";
    }
}
