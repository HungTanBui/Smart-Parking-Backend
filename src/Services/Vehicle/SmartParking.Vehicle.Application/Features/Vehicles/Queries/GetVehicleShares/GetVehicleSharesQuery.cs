using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleShares;

/// <summary>
/// Query to retrieve all active shares for a vehicle (Owner only).
/// </summary>
/// <param name="VehicleId">The vehicle identifier.</param>
/// <param name="OwnerUserId">The vehicle owner's user identifier.</param>
public record GetVehicleSharesQuery(Guid VehicleId, Guid OwnerUserId) : IRequest<List<VehicleShareDto>>;

