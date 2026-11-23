using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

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
public sealed record CreateReservationRequest(
    Guid ParkingLotId,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    string? BookingType = null);

/// <summary>
/// DTO representing reservation details returned to clients.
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
    string? CustomerEmail = null)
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
            entity.CreatedAt);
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
/// <param name="TotalAmount">Calculated total fee in VND.</param>
/// <param name="TotalHours">Duration in fractional hours.</param>
/// <param name="HourlyRate">Hourly rate applied.</param>
public sealed record ReservationQuoteDto(
    Guid ParkingLotId,
    DateTime StartTime,
    DateTime EndTime,
    string BookingType,
    long TotalAmount,
    double TotalHours,
    long HourlyRate);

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
