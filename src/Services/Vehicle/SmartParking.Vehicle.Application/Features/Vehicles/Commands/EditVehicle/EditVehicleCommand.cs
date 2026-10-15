using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

public record EditVehicleCommand(
    Guid UserId,
    string VehicleId,
    string? CustomName,
    string? VehicleColor,
    string? EngineType
) : IRequest<VehicleDto>;
