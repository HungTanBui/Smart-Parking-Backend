using MediatR;
using SmartParking.Booking.Application.DTOs;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;

/// <summary>
/// Command to create a 15-minute pending reservation for a parking slot.
/// </summary>
/// <param name="UserId">ID of the reserving user.</param>
/// <param name="ParkingLotId">ID of the parking lot.</param>
/// <param name="SlotId">Optional specific slot ID.</param>
/// <param name="PlateNumber">License plate number.</param>
/// <param name="VehicleType">Vehicle type code.</param>
/// <param name="StartTime">Start time (UTC).</param>
/// <param name="EndTime">End time (UTC).</param>
/// <param name="BookingType">Hourly or Monthly.</param>
public record CreatePendingReservationCommand(
    Guid UserId,
    Guid ParkingLotId,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    string? BookingType = null) : IRequest<ReservationDto>
{
    /// <summary>
    /// Gets whether this booking request is for a monthly pass.
    /// </summary>
    public bool IsMonthly => string.Equals(BookingType, "Monthly", StringComparison.OrdinalIgnoreCase);
}
