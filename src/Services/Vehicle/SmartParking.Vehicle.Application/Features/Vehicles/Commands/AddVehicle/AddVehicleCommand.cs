using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;

/// <summary>VehicleType: "Car" (or empty = Car); other types are rejected for now.</summary>
public record AddVehicleCommand(
    Guid UserId,
    string LicensePlate,
    string? EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment = false,
    string? VehicleType = null
) : IRequest<VehicleDto>;
