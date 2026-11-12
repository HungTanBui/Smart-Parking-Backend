using MediatR;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.ResendVehicleShare;

/// <summary>
/// Command to resend the vehicle access notification to a shared user (Owner only).
/// </summary>
/// <param name="VehicleId">The vehicle identifier.</param>
/// <param name="ShareId">The share record identifier.</param>
/// <param name="OwnerUserId">The vehicle owner's user identifier.</param>
public record ResendVehicleShareCommand(Guid VehicleId, Guid ShareId, Guid OwnerUserId) : IRequest;

