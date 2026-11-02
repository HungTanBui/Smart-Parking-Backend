namespace SmartParking.Vehicle.Application.Common.Constants;

/// <summary>
/// Vehicle-specific error codes (UPPER_SNAKE_CASE). Generic codes are in
/// <see cref="SmartParking.Shared.Contracts.Errors.CommonErrorCodes"/>.
/// </summary>
public static class ErrorCodes
{
    public const string PlateInUse = "VEHICLE_PLATE_IN_USE";
    public const string VehicleInUse = "VEHICLE_IN_USE";
}
