using MediatR;
using SmartParking.Booking.Application.DTOs;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;

/// <summary>
/// Command to register a new monthly parking subscription (Random slot plan only).
/// </summary>
/// <param name="UserId">ID of the registering user.</param>
/// <param name="ParkingLotId">ID of the parking lot.</param>
/// <param name="PlanType">Slot allocation mode (defaults to and only supports "Random").</param>
/// <param name="SlotId">Unused for random-slot subscriptions; must be null.</param>
/// <param name="PlateNumber">Vehicle license plate number.</param>
/// <param name="VehicleType">Vehicle type code.</param>
/// <param name="StartDate">Subscription start timestamp (UTC).</param>
/// <param name="Months">Number of months (1..12).</param>
public sealed record CreateSubscriptionCommand(
    Guid UserId,
    Guid ParkingLotId,
    string? PlanType,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartDate,
    int Months) : IRequest<SubscriptionDto>;
