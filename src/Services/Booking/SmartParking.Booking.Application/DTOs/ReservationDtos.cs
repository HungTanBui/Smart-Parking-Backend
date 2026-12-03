using System.Globalization;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Application.DTOs;

/// <summary>
/// Request to create a 15-minute pending reservation.
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="SlotId">Optional specific slot identifier to book.</param>
/// <param name="PlateNumber">Vehicle plate number.</param>
/// <param name="VehicleType">Type of vehicle (e.g., car4, car7, moto).</param>
/// <param name="StartTime">Reservation start time (UTC).</param>
/// <param name="EndTime">Reservation end time (UTC). Ignored for monthly bookings.</param>
/// <param name="BookingType">"Hourly" (default) or "Monthly".</param>
/// <param name="VoucherCode">Optional discount voucher code applied at checkout.</param>
/// <param name="PaymentMethod">Optional checkout payment method (<c>wallet</c>, <c>payos</c>, <c>vnpay</c>).</param>
public sealed record CreateReservationRequest(
    Guid ParkingLotId,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    string? BookingType = null,
    string? VoucherCode = null,
    string? PaymentMethod = null);

/// <summary>
/// DTO representing reservation details returned to clients.
/// <c>PeakSurcharge</c> is the peak-hour surcharge locked at booking, already included in <c>TotalAmount</c>;
/// <c>PeakMinutes</c> the booked minutes inside peak windows.
/// </summary>
public sealed record ReservationDto(
    Guid Id,
    string ReservationCode,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string PlateNumber,
    string VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    DateTime HoldExpiresAt,
    int RemainingHoldSeconds,
    string Status,
    long TotalAmount,
    DateTime? ConfirmedAt = null,
    DateTime? CancelledAt = null,
    string? ParkingLotName = null,
    string BookingType = "Hourly",
    int? CancellationRefundPercent = null,
    DateTime? CreatedAt = null,
    long? RefundAmount = null,
    string? RefundChannel = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? CustomerEmail = null,
    long PeakSurcharge = 0,
    int PeakMinutes = 0,
    long? OriginalAmount = null,
    long? BaseAmount = null,
    long? OvernightAmount = null,
    string? VoucherCode = null,
    long? DiscountAmount = null)
{
    /// <summary>
    /// Resolves the canonical 5-state history lifecycle status string (<c>Pending</c>, <c>Confirmed</c>,
    /// <c>Active</c>, <c>Expired</c>, or <c>Cancelled</c>) for a reservation at <paramref name="nowUtc"/>.
    /// A confirmed reservation only becomes <c>Active</c> when the vehicle has actually checked into the lot.
    /// </summary>
    /// <param name="entity">The reservation entity.</param>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <param name="isCheckedIn">True when the vehicle is currently checked into the parking lot.</param>
    /// <returns>Canonical lifecycle status name.</returns>
    public static string ResolveLifecycleStatus(Reservation entity, DateTime nowUtc, bool isCheckedIn = false) => entity.Status switch
    {
        ReservationStatus.Pending => entity.HoldExpiresAt > nowUtc ? "Pending" : "Cancelled",
        ReservationStatus.Confirmed when isCheckedIn => "Active",
        ReservationStatus.Confirmed when entity.EndTime < nowUtc => "Expired",
        ReservationStatus.Confirmed => "Confirmed",
        ReservationStatus.Completed => "Expired",
        ReservationStatus.Expired => "Cancelled",
        ReservationStatus.Cancelled => "Cancelled",
        _ => entity.Status.ToString()
    };

    /// <summary>
    /// Maps a domain entity <see cref="Reservation"/> to <see cref="ReservationDto"/>.
    /// </summary>
    /// <param name="entity">The reservation entity.</param>
    /// <param name="nowUtc">Reference UTC timestamp for remaining hold and lifecycle status calculation.</param>
    /// <param name="isCheckedIn">True when the vehicle is currently checked into the parking lot.</param>
    /// <returns>A new <see cref="ReservationDto"/>.</returns>
    public static ReservationDto FromEntity(Reservation entity, DateTime? nowUtc = null, bool isCheckedIn = false)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var remainingSeconds = entity.Status == ReservationStatus.Pending && entity.HoldExpiresAt > now
            ? (int)Math.Min(900, Math.Max(0, Math.Ceiling((entity.HoldExpiresAt - now).TotalSeconds)))
            : 0;

        return new ReservationDto(
            entity.Id,
            entity.ReservationCode,
            entity.ParkingLotId,
            entity.SlotId,
            entity.SlotCode,
            entity.PlateNumber,
            entity.VehicleType,
            entity.StartTime,
            entity.EndTime,
            entity.HoldExpiresAt,
            remainingSeconds,
            ResolveLifecycleStatus(entity, now, isCheckedIn),
            entity.TotalAmount,
            entity.ConfirmedAt,
            entity.CancelledAt,
            entity.ParkingLotName,
            entity.BookingType.ToString(),
            entity.CancellationRefundPercent,
            entity.CreatedAt,
            PeakSurcharge: entity.PeakSurchargeVnd ?? 0,
            PeakMinutes: entity.PeakMinutes ?? 0,
            OriginalAmount: entity.OriginalAmount,
            BaseAmount: entity.BaseAmount,
            OvernightAmount: entity.OvernightAmount,
            VoucherCode: entity.VoucherCode,
            DiscountAmount: entity.DiscountAmount);
    }
}

/// <summary>
/// Aggregated counts of a user's reservations grouped by the 5 effective UI lifecycle states.
/// </summary>
/// <param name="Total">Total non-failed reservations matching the filter.</param>
/// <param name="PendingPayment">Active unpaid holds within the 15-minute window.</param>
/// <param name="Confirmed">Paid reservations scheduled in the future.</param>
/// <param name="Active">Paid reservations currently inside their scheduled time window.</param>
/// <param name="Expired">Paid reservations whose scheduled end time has passed (or completed stays).</param>
/// <param name="Cancelled">User/lot cancellations plus expired or lapsed unpaid holds.</param>
public sealed record ReservationHistorySummaryDto(
    int Total,
    int PendingPayment,
    int Confirmed,
    int Active,
    int Expired,
    int Cancelled);

/// <summary>
/// Quote response DTO for previewing reservation fee before booking (Bug H8 fix).
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="StartTime">Start time (UTC).</param>
/// <param name="EndTime">End time (UTC).</param>
/// <param name="BookingType">Hourly or Monthly.</param>
/// <param name="TotalAmount">Calculated total fee in VND, peak-hour surcharge included.</param>
/// <param name="TotalHours">Duration in fractional hours.</param>
/// <param name="HourlyRate">Hourly rate applied.</param>
/// <param name="BaseAmount">Time-based fee without the peak surcharge, VND (the monthly fee for monthly bookings).</param>
/// <param name="PeakSurcharge">Extra charged for the time inside peak windows, VND (sum of <paramref name="PeakLines"/>).</param>
/// <param name="OvernightAmount">Overnight fee, VND (never scaled).</param>
/// <param name="PeakMinutes">Booked minutes inside peak windows.</param>
/// <param name="OvernightPeriods">Overnight periods the booking touches.</param>
/// <param name="PeakLines">Surcharge per peak window occurrence; the mapping always sets at least an empty list.</param>
/// <param name="Blocks">Billing blocks of the base fee (the surcharge is shown through <paramref name="PeakLines"/>).</param>
public sealed record ReservationQuoteDto(
    Guid ParkingLotId,
    DateTime StartTime,
    DateTime EndTime,
    string BookingType,
    long TotalAmount,
    double TotalHours,
    long HourlyRate,
    long BaseAmount = 0,
    long PeakSurcharge = 0,
    long OvernightAmount = 0,
    int PeakMinutes = 0,
    int OvernightPeriods = 0,
    IReadOnlyList<PeakLineDto>? PeakLines = null,
    IReadOnlyList<FeeBlockDto>? Blocks = null);

/// <summary>
/// One peak surcharge line (same JSON shape in Booking and Session).
/// </summary>
/// <param name="Kind">Always <c>Peak</c>.</param>
/// <param name="Label">Vietnamese label, e.g. "Giờ cao điểm 17:00–19:00 (T2 23/11)".</param>
/// <param name="Start">Start of the first minute billed in the window (UTC).</param>
/// <param name="End">End of the last minute billed in the window (UTC).</param>
/// <param name="ScheduleStart">Configured window start "HH:mm".</param>
/// <param name="ScheduleEnd">Configured window end "HH:mm".</param>
/// <param name="Minutes">Minutes billed in the window.</param>
/// <param name="Multiplier">Window multiplier, e.g. 1.2.</param>
/// <param name="Amount">Surcharge of the line, VND.</param>
public sealed record PeakLineDto(
    string Kind,
    string Label,
    DateTime Start,
    DateTime End,
    string? ScheduleStart,
    string? ScheduleEnd,
    int Minutes,
    decimal Multiplier,
    long Amount)
{
    /// <summary>
    /// Maps a calculator line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The DTO.</returns>
    public static PeakLineDto From(PeakLine line) => new(
        line.Kind.ToString(),
        PeakLineLabels.Vietnamese(line),
        line.WindowStartUtc,
        line.WindowEndUtc,
        line.ScheduleStart?.ToString("HH:mm", CultureInfo.InvariantCulture),
        line.ScheduleEnd?.ToString("HH:mm", CultureInfo.InvariantCulture),
        line.Minutes,
        line.Multiplier,
        line.Amount);
}

/// <summary>
/// One billing block of the base fee (same JSON shape in Booking and Session).
/// </summary>
/// <param name="Kind"><c>FirstBlock</c>, <c>Hourly</c> or <c>Extended</c>.</param>
/// <param name="Start">Block start (UTC).</param>
/// <param name="End">Block end (UTC); may be after the real end because of rounding.</param>
/// <param name="Minutes">Block length.</param>
/// <param name="Price">Block price, VND.</param>
public sealed record FeeBlockDto(string Kind, DateTime Start, DateTime End, int Minutes, long Price)
{
    /// <summary>
    /// Maps a calculator block.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>The DTO.</returns>
    public static FeeBlockDto From(FeeBlock block) =>
        new(block.Kind.ToString(), block.StartUtc, block.EndUtc, block.Minutes, block.Price);
}

/// <summary>
/// Minimal slot DTO containing only valuable availability metadata returned to clients.
/// </summary>
/// <param name="Id">Unique slot identifier.</param>
/// <param name="SlotCode">Human-readable slot code (e.g., G-A01, A01).</param>
/// <param name="FloorNumber">Zero-based floor index (0 = Ground/Outdoor/B1, 1+ = other levels).</param>
/// <param name="ZoneName">Parking zone name.</param>
/// <param name="SlotType">Compatible slot type (e.g., Standard, EV).</param>
public sealed record BookableSlotDto(
    Guid Id,
    string SlotCode,
    int FloorNumber,
    string ZoneName,
    string SlotType);

/// <summary>
/// Minimal privacy-safe DTO representing an already booked time interval for a parking slot.
/// Excludes user PII, license plates, and redundant internal metadata.
/// </summary>
/// <param name="SlotCode">Human-readable slot code (e.g., G-A01, A01).</param>
/// <param name="StartTime">Booked window start time (UTC).</param>
/// <param name="EndTime">Booked window end time (UTC).</param>
public sealed record SlotBookedIntervalDto(
    string SlotCode,
    DateTime StartTime,
    DateTime EndTime);

/// <summary>
/// Request payload for extending an active hourly reservation.
/// </summary>
/// <param name="NewEndTime">Requested new end time (UTC or offset-aware ISO-8601).</param>
/// <param name="PayNow">True to pay immediately via wallet/gateway; false to pay at the exit gate.</param>
public sealed record ExtendReservationRequest(
    DateTime NewEndTime,
    bool PayNow);

/// <summary>
/// Price quote and availability check result for extending an hourly reservation.
/// </summary>
/// <param name="ReservationId">Target reservation identifier.</param>
/// <param name="CurrentEndTime">Current reservation end time (UTC).</param>
/// <param name="NewEndTime">Requested new end time (UTC).</param>
/// <param name="ExtraMinutes">Additional minutes requested.</param>
/// <param name="AmountVnd">Incremental fee in VND for the extended period.</param>
/// <param name="Available">Whether the extension can currently be applied.</param>
/// <param name="Reason">Vietnamese reason when <paramref name="Available"/> is <c>false</c>; otherwise <c>null</c>.</param>
public sealed record ReservationExtensionQuoteDto(
    Guid ReservationId,
    DateTime CurrentEndTime,
    DateTime NewEndTime,
    int ExtraMinutes,
    long AmountVnd,
    bool Available,
    string? Reason);

/// <summary>
/// DTO representing a reservation extension record returned to clients.
/// </summary>
/// <param name="Id">Extension identifier.</param>
/// <param name="ReservationId">Parent reservation identifier.</param>
/// <param name="OldEndTime">Reservation end time before extension (UTC).</param>
/// <param name="NewEndTime">Reservation end time after extension (UTC).</param>
/// <param name="AmountVnd">Incremental extension fee in VND.</param>
/// <param name="PayNow">Whether immediate payment was chosen.</param>
/// <param name="Status">Extension status (<c>AwaitingPayment</c>, <c>Paid</c>, or <c>PayAtExit</c>).</param>
public sealed record ReservationExtensionDto(
    Guid Id,
    Guid ReservationId,
    DateTime OldEndTime,
    DateTime NewEndTime,
    long AmountVnd,
    bool PayNow,
    string Status)
{
    /// <summary>
    /// Maps a <see cref="ReservationExtension"/> domain entity to <see cref="ReservationExtensionDto"/>.
    /// </summary>
    /// <param name="entity">The extension entity.</param>
    /// <returns>A new <see cref="ReservationExtensionDto"/>.</returns>
    public static ReservationExtensionDto FromEntity(ReservationExtension entity) => new(
        entity.Id,
        entity.ReservationId,
        entity.OldEndTime,
        entity.NewEndTime,
        entity.AmountVnd,
        entity.PayNow,
        entity.Status.ToString());
}
