using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.ShareVehicle;

/// <summary>
/// Command to share vehicle access with another registered user by email (BR-VEH-03).
/// </summary>
/// <param name="VehicleId">The vehicle ID.</param>
/// <param name="OwnerUserId">The vehicle owner user ID.</param>
/// <param name="RecipientEmail">The recipient user's email address.</param>
/// <param name="RecipientName">Optional recipient nickname or full name.</param>
public record ShareVehicleCommand(
    Guid VehicleId,
    Guid OwnerUserId,
    string RecipientEmail,
    string? RecipientName) : IRequest<VehicleShareDto>;

