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
/// <param name="PaidEndTimeUtc">End of the window actually paid for; earlier than <paramref name="EndTimeUtc"/> while an
/// extension is still unpaid (pay at exit). Null = the whole window is paid.</param>
public sealed record PrepaidBookingInfo(
    Guid ReservationId,
    string ReservationCode,
    long PrepaidAmountVnd,
    Guid? SlotId = null,
    string? SlotCode = null,
    string BookingType = "Hourly",
    DateTime? StartTimeUtc = null,
    DateTime? EndTimeUtc = null,
    bool SegmentedPricing = false,
    DateTime? PaidEndTimeUtc = null)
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
            ? pricing with { PeakWindows = null }
            : pricing;
}

/// <summary>Tri-state status when querying Booking Service for prepaid coverage.</summary>
public enum PrepaidLookupStatus
{
    Found = 1,
    NotFound = 2,
    ServiceUnavailable = 3
}

/// <summary>Result of looking up a prepaid booking or monthly subscription from Booking Service.</summary>
/// <param name="Status">Lookup outcome distinguishing valid booking, confirmed absence, or transient outage.</param>
/// <param name="Booking">Matched booking details when <paramref name="Status"/> is <see cref="PrepaidLookupStatus.Found"/>.</param>
public sealed record PrepaidBookingLookupResult(
    PrepaidLookupStatus Status,
    PrepaidBookingInfo? Booking = null);

/// <summary>Outcome of calling Booking Service to mark a single-stay reservation completed after check-out.</summary>
/// <param name="Success">True when Booking completed the reservation or skipped idempotently.</param>
/// <param name="IsTransientFailure">True when Booking could not be reached or timed out and should be retried.</param>
/// <param name="Message">Optional status or error message.</param>
public sealed record BookingCompletionResult(
    bool Success,
    bool IsTransientFailure = false,
    string? Message = null);

/// <summary>Structured reason explaining why a plate cannot enter using a booking at arrival time.</summary>
/// <param name="Reason">Machine-readable code such as TOO_EARLY, NOT_PAID, USED, ENDED, or OTHER_LOT.</param>
/// <param name="Message">Localized message explaining the booking status for gate operators.</param>
/// <param name="ReservationId">Matched future reservation ID when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="ReservationCode">Matched future reservation code when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="SlotId">Reserved slot ID when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="SlotCode">Reserved slot code when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="BookingType">Booking type ("Hourly" or "Monthly") when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="StartTimeUtc">Scheduled start time (UTC) when <see cref="Reason"/> is TOO_EARLY.</param>
public sealed record NoBookingExplanation(
    string Reason,
    string Message,
    Guid? ReservationId = null,
    string? ReservationCode = null,
    Guid? SlotId = null,
    string? SlotCode = null,
    string? BookingType = null,
    DateTime? StartTimeUtc = null)
{
    /// <summary>
    /// Converts a <c>TOO_EARLY</c> explanation carrying reservation details into a <see cref="PrepaidBookingInfo"/>.
    /// </summary>
    /// <returns>The booking info when <see cref="ReservationId"/> is available; otherwise <c>null</c>.</returns>
    public PrepaidBookingInfo? ToEarlyBookingInfo() =>
        ReservationId is { } resId && resId != Guid.Empty
            ? new PrepaidBookingInfo(
                resId,
                ReservationCode ?? string.Empty,
                PrepaidAmountVnd: 0,
                SlotId: SlotId,
                SlotCode: SlotCode,
                BookingType: string.IsNullOrWhiteSpace(BookingType) ? "Hourly" : BookingType,
                StartTimeUtc: StartTimeUtc)
            : null;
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
    /// Queries Booking Service by known reservation or monthly subscription ID with tri-state outage awareness.
    /// Returns <c>null</c> only from unconfigured test doubles for backward-compatible fallback.
    /// </summary>
    /// <param name="reservationId">Session-linked reservation or subscription identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Lookup result distinguishing found, absent, and transient unavailability.</returns>
    Task<PrepaidBookingLookupResult?> LookupByReservationIdAsync(Guid reservationId, CancellationToken cancellationToken = default) =>
        Task.FromResult<PrepaidBookingLookupResult?>(null);

    /// <summary>
    /// Queries Booking Service by plate, lot, and entry timestamp with tri-state outage awareness.
    /// Returns <c>null</c> only from unconfigured test doubles for backward-compatible fallback.
    /// </summary>
    /// <param name="plate">Entry plate of the session.</param>
    /// <param name="parkingLotId">Lot of the session.</param>
    /// <param name="entryTimeUtc">When the vehicle entered (UTC).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Lookup result distinguishing found, absent, and transient unavailability.</returns>
    Task<PrepaidBookingLookupResult?> LookupAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, CancellationToken cancellationToken = default) =>
        Task.FromResult<PrepaidBookingLookupResult?>(null);

    /// <summary>
    /// Queries Booking Service by plate, lot, entry timestamp, and stay end timestamp with tri-state outage awareness.
    /// </summary>
    /// <param name="plate">Entry plate of the session.</param>
    /// <param name="parkingLotId">Lot of the session.</param>
    /// <param name="entryTimeUtc">When the vehicle entered (UTC).</param>
    /// <param name="untilUtc">When the stay ended (UTC).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Lookup result distinguishing found, absent, and transient unavailability.</returns>
    async Task<PrepaidBookingLookupResult?> LookupForStayAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime untilUtc, CancellationToken cancellationToken = default)
    {
        var stay = await FindForStayAsync(plate, parkingLotId, entryTimeUtc, untilUtc, cancellationToken);
        return stay != null
            ? new PrepaidBookingLookupResult(PrepaidLookupStatus.Found, stay)
            : await LookupAsync(plate, parkingLotId, entryTimeUtc, cancellationToken);
    }

    /// <summary>
    /// Tells Booking the prepayment was used by a stay, so the booking cannot be deducted again at a later check-out.
    /// </summary>
    /// <param name="reservationId">Booking that was deducted.</param>
    /// <param name="sessionId">Session that consumed it.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the call ends; never throws when Booking is unreachable (the vehicle already left).</returns>
    Task CompleteReservationAsync(Guid reservationId, Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells Booking the prepayment was consumed and reports whether a transient failure occurred for outbox retry.
    /// Returns <c>null</c> only from unconfigured test doubles for backward-compatible fallback.
    /// </summary>
    /// <param name="reservationId">Booking or subscription identifier.</param>
    /// <param name="sessionId">Completed session identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Structured completion result indicating success or transient failure.</returns>
    Task<BookingCompletionResult?> CompleteReservationWithOutcomeAsync(Guid reservationId, Guid sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult<BookingCompletionResult?>(null);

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

    /// <summary>
    /// Why <paramref name="plate"/> has no booking to enter <paramref name="parkingLotId"/> with now,
    /// returning both structured reason code and message when available.
    /// </summary>
    /// <param name="plate">Plate read or entered at the gate.</param>
    /// <param name="parkingLotId">Lot of the gate.</param>
    /// <param name="atUtc">Arrival time (UTC).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The reason code and message, or null when unavailable.</returns>
    async Task<NoBookingExplanation?> ExplainNoBookingDetailAsync(string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken = default)
    {
        var message = await ExplainNoBookingAsync(plate, parkingLotId, atUtc, cancellationToken);
        return string.IsNullOrWhiteSpace(message)
            ? null
            : new NoBookingExplanation(string.Empty, message);
    }
}

internal static class PrepaidBookingLookupExtensions
{
    /// <summary>
    /// Determines whether an entry booking explanation indicates the vehicle arrived before its allowed check-in window.
    /// </summary>
    /// <param name="reason">Structured reason code returned by Booking Service.</param>
    /// <param name="message">Localized explanation text returned by Booking Service.</param>
    /// <returns><c>true</c> if the vehicle arrived too early for its booking; otherwise <c>false</c>.</returns>
    public static bool IsTooEarlyReason(string? reason, string? message) =>
        string.Equals(reason?.Trim(), "TOO_EARLY", StringComparison.OrdinalIgnoreCase) ||
        (!string.IsNullOrWhiteSpace(message) &&
         message.Contains("chỉ được vào sớm", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Resolves the UI ticket type label ("Đặt trước" or "Vé tháng") for a <c>TOO_EARLY</c> booking explanation.
    /// </summary>
    /// <param name="explanation">Structured explanation returned by Booking Service.</param>
    /// <returns>"Vé tháng" when monthly; otherwise "Đặt trước".</returns>
    public static string ResolveEarlyTicketType(this NoBookingExplanation? explanation)
    {
        if (!string.IsNullOrWhiteSpace(explanation?.BookingType))
        {
            return string.Equals(explanation.BookingType.Trim(), "Monthly", StringComparison.OrdinalIgnoreCase)
                ? "Vé tháng"
                : "Đặt trước";
        }

        return !string.IsNullOrWhiteSpace(explanation?.Message) &&
               explanation.Message.StartsWith("Vé tháng", StringComparison.OrdinalIgnoreCase)
            ? "Vé tháng"
            : "Đặt trước";
    }

    /// <summary>
    /// Returns entry warnings relevant to the present stay and omits historical expired bookings.
    /// </summary>
    /// <param name="lookup">The Booking service client.</param>
    /// <param name="plate">Entry license plate.</param>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="atUtc">Arrival timestamp in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured explanation if any reason was returned; otherwise <c>null</c>.</returns>
    public static async Task<NoBookingExplanation?> ExplainNoBookingSafeAsync(
        this IPrepaidBookingLookup lookup, string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken)
    {
        var detail = await lookup.ExplainNoBookingDetailAsync(plate, parkingLotId, atUtc, cancellationToken);
        if (detail == null)
        {
            var fallback = await lookup.ExplainNoBookingAsync(plate, parkingLotId, atUtc, cancellationToken);
            if (string.IsNullOrWhiteSpace(fallback)) return null;
            detail = new NoBookingExplanation(string.Empty, fallback);
        }

        if (string.IsNullOrWhiteSpace(detail.Message)) return null;

        var ended = string.Equals(detail.Reason?.Trim(), "ENDED", StringComparison.OrdinalIgnoreCase)
            || (string.IsNullOrWhiteSpace(detail.Reason) &&
                (detail.Message.Contains("đã hết giờ", StringComparison.OrdinalIgnoreCase) ||
                 detail.Message.Contains("đã hết hạn", StringComparison.OrdinalIgnoreCase)));
        return ended ? null : detail;
    }
    /// <summary>Finds the booking at entry time and checks it against any reservation already linked to the session.</summary>
    /// <param name="lookup">The optional Booking service client.</param>
    /// <param name="session">The parking session being looked up.</param>
    /// <param name="cancellationToken">Cancellation token for the lookup.</param>
    /// <param name="untilUtc">Optional end of the stay.</param>
    /// <returns>The matching reservation, or null when it cannot be verified.</returns>
    public static async Task<PrepaidBookingInfo?> FindMatchingAsync(
        this IPrepaidBookingLookup? lookup, ParkingSession session, CancellationToken cancellationToken, DateTime? untilUtc = null)
    {
        var outcome = await lookup.LookupForSessionSafeAsync(session, cancellationToken, untilUtc);
        return outcome.Status == PrepaidLookupStatus.Found ? outcome.Booking : null;
    }

    /// <summary>
    /// Looks up prepaid booking coverage prioritizing the session's linked reservation ID and falling back
    /// cleanly to stay/entry lookup for legacy unlinked or early-entry sessions and test doubles.
    /// </summary>
    /// <param name="lookup">The optional Booking service client.</param>
    /// <param name="session">The parking session being evaluated.</param>
    /// <param name="cancellationToken">Cancellation token for the lookup.</param>
    /// <param name="untilUtc">Optional end of the stay to match early-entry overlapping bookings.</param>
    /// <returns>Tri-state lookup result indicating found, confirmed absent, or service unavailable.</returns>
    public static async Task<PrepaidBookingLookupResult> LookupForSessionSafeAsync(
        this IPrepaidBookingLookup? lookup, ParkingSession session, CancellationToken cancellationToken, DateTime? untilUtc = null)
    {
        if (lookup == null)
        {
            return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
        }

        if (session.ReservationId is { } linkedId && linkedId != Guid.Empty)
        {
            var byId = await lookup.LookupByReservationIdAsync(linkedId, cancellationToken);
            if (byId != null)
            {
                return byId;
            }
        }

        var byPlate = session.ReservationId == null && untilUtc.HasValue
            ? await lookup.LookupForStayAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, untilUtc.Value, cancellationToken)
            : await lookup.LookupAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, cancellationToken);
        if (byPlate != null)
        {
            if (session.ReservationId is { } expectedId && expectedId != Guid.Empty &&
                byPlate.Status == PrepaidLookupStatus.Found && byPlate.Booking?.ReservationId != expectedId)
            {
                return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
            }

            return byPlate;
        }

        var legacy = session.ReservationId == null && untilUtc.HasValue
            ? await lookup.FindForStayAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, untilUtc.Value, cancellationToken)
            : await lookup.FindAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, cancellationToken);
        if (session.ReservationId is { } legacyExpectedId && legacyExpectedId != Guid.Empty &&
            legacy?.ReservationId != legacyExpectedId)
        {
            return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
        }

        return legacy != null
            ? new PrepaidBookingLookupResult(PrepaidLookupStatus.Found, legacy)
            : new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
    }

    /// <summary>
    /// Completes a consumed reservation through the detailed outcome method when available,
    /// falling back safely to legacy test doubles.
    /// </summary>
    /// <param name="lookup">The optional Booking service client.</param>
    /// <param name="reservationId">Reservation identifier to complete.</param>
    /// <param name="sessionId">Consuming session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completion outcome.</returns>
    public static async Task<BookingCompletionResult> CompleteReservationSafeAsync(
        this IPrepaidBookingLookup? lookup, Guid reservationId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (lookup == null)
        {
            return new BookingCompletionResult(true);
        }

        var outcome = await lookup.CompleteReservationWithOutcomeAsync(reservationId, sessionId, cancellationToken);
        if (outcome != null)
        {
            return outcome;
        }

        await lookup.CompleteReservationAsync(reservationId, sessionId, cancellationToken);
        return new BookingCompletionResult(true);
    }
}

/// <summary>Applies a prepaid booking to the fee computed at the gate.</summary>
public static class PrepaidBookingFee
{
    /// <summary>
    /// Returns zero (plus any penalty surcharge) for a paid stay within its reservation window,
    /// otherwise applies the prepaid amount as credit.
    /// </summary>
    /// <param name="computedFeeVnd">Fee of the stay (including any penalty surcharge).</param>
    /// <param name="booking">Prepaid booking, if any.</param>
    /// <param name="entryTimeUtc">When the stay began, if known.</param>
    /// <param name="exitTimeUtc">When the stay ended, if known.</param>
    /// <param name="penaltySurchargeVnd">Penalty surcharge already included in <paramref name="computedFeeVnd"/>.</param>
    /// <returns>The amount to collect.</returns>
    public static long Remaining(
        long computedFeeVnd,
        PrepaidBookingInfo? booking,
        DateTime? entryTimeUtc = null,
        DateTime? exitTimeUtc = null,
        long penaltySurchargeVnd = 0)
    {
        if (booking is not { PrepaidAmountVnd: > 0 })
        {
            return computedFeeVnd;
        }

        // An unpaid extension must not make the extended time free: only the paid window counts as covered.
        if (booking.StartTimeUtc is { } startsAt && (booking.PaidEndTimeUtc ?? booking.EndTimeUtc) is { } endsAt &&
            entryTimeUtc is { } entry && exitTimeUtc is { } exit &&
            startsAt <= entry && entry <= exit && exit <= endsAt)
        {
            return Math.Max(0, penaltySurchargeVnd);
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
