namespace SmartParking.Vehicle.Application.DTOs;

public record OcrVehicleResult(
    string LicensePlate,
    string? VehicleBrand,
    string? VehicleModel,
    string? VehicleColor,
    string? EngineNumber = null,
    string? ChassisNumber = null,
    string? RawText = null
);
