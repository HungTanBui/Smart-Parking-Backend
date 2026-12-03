using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;

public record GetMyVehiclesQuery(Guid UserId) : IRequest<List<VehicleDto>>;
