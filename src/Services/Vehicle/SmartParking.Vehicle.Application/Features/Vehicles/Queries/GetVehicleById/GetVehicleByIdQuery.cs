using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleById;

public record GetVehicleByIdQuery(Guid UserId, Guid VehicleId) : IRequest<VehicleDto>;
