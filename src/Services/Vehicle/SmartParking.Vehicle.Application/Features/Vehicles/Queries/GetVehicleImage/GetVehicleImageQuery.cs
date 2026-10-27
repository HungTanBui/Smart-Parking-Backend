using MediatR;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleImage;

public record GetVehicleImageQuery(Guid UserId, Guid VehicleId) : IRequest<VehicleImageContent>;
