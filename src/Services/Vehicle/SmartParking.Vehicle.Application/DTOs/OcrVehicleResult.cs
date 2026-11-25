namespace SmartParking.Vehicle.Application.DTOs;

public record OcrVehicleResult(
    string? LicensePlate,
    string? VehicleBrand,
    string? VehicleModel,
    string? VehicleColor,
    IReadOnlyList<string> NeedsReview);
