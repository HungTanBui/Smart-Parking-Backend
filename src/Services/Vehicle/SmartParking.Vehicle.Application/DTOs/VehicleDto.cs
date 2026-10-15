namespace SmartParking.Vehicle.Application.DTOs;

public record VehicleDto(
    string VehicleId,
    string LicensePlate,
    string EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment = false,
    Guid? Id = null,
    bool IsActive = true
);
