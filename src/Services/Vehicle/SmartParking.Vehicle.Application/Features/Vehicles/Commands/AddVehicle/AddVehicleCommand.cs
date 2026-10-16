using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;

public record AddVehicleCommand(
    Guid UserId,
    string LicensePlate,
    string? EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment = false
) : IRequest<VehicleDto>;
