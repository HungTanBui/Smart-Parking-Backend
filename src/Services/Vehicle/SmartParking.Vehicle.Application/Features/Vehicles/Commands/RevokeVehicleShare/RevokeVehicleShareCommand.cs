using MediatR;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.RevokeVehicleShare;

/// <summary>
/// Command to revoke shared access to a vehicle (Owner only).
/// </summary>
/// <param name="VehicleId">The vehicle identifier.</param>
/// <param name="ShareId">The share record identifier.</param>
/// <param name="OwnerUserId">The vehicle owner's user identifier.</param>
public record RevokeVehicleShareCommand(Guid VehicleId, Guid ShareId, Guid OwnerUserId) : IRequest;

