using SmartParking.Vehicle.Domain.Enums;

namespace SmartParking.Vehicle.Application.Common.Validation;

/// <summary>
/// The API accepts only cars for now (OR-LOT-10 / CON-03). "Motorbike" stays in the enum
/// for later but is rejected here. Accepts "Car" (any case) or "1"; empty means Car.
/// </summary>
public static class VehicleTypeParser
{
    public static bool TryParseSupported(string? value, out VehicleType vehicleType)
    {
        vehicleType = VehicleType.Car;
        if (string.IsNullOrWhiteSpace(value))
            return true;

        var trimmed = value.Trim();
        return trimmed == "1" || trimmed.Equals(nameof(VehicleType.Car), StringComparison.OrdinalIgnoreCase);
    }
}
