using System.Text.Json.Serialization;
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
    string BookingType = "Hourly")
{
    /// <summary>
    /// Maps a domain entity <see cref="Reservation"/> to <see cref="ReservationDto"/>.
    /// </summary>
    /// <param name="entity">The reservation entity.</param>
    /// <param name="nowUtc">Reference UTC timestamp for remaining hold calculation.</param>
    /// <returns>A new <see cref="ReservationDto"/>.</returns>
    public static ReservationDto FromEntity(Reservation entity, DateTime? nowUtc = null)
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
            entity.Status.ToString(),
            entity.TotalAmount,
            entity.ConfirmedAt,
            entity.CancelledAt,
            entity.ParkingLotName,
            entity.BookingType.ToString());
    }
}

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
/// Lightweight slot DTO returned by availability queries.
/// </summary>
public sealed record BookableSlotDto(
    Guid Id,
    string SlotCode,
    Guid FloorId,
    int FloorNumber,
    Guid ZoneId,
    string ZoneName,
    string SlotType,
    string Status,
    bool IsActive);
