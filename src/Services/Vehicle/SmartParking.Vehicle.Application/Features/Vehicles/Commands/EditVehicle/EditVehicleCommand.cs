using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

/// <summary>
/// PUT /api/vehicles/{id}: full update of the editable fields (the plate may change).
/// AutoPayment = null keeps the current value.
/// </summary>
public record EditVehicleCommand(
    Guid UserId,
    Guid VehicleId,
    string? LicensePlate,
    string? VehicleType,
    string? EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool? AutoPayment = null,
    string? AutoPaymentPin = null
) : IRequest<VehicleDto>;
