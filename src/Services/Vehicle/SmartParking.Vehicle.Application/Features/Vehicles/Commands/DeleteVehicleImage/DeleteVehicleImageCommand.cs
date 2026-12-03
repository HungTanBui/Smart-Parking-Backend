using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.DeleteVehicleImage;

public record DeleteVehicleImageCommand(Guid UserId, Guid VehicleId) : IRequest<VehicleDto>;
