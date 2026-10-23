using System.Globalization;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.Features.ParkingLots.Common;

/// <summary>Parses the string fields of lot requests; shared by validators and the input mapper.</summary>
public static class ParkingLotFieldParser
{
    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>Amenity by name only (case-insensitive); numbers and combined flags are rejected.</summary>
    public static bool TryParseAmenity(string? value, out LotAmenities amenity)
    {
        amenity = LotAmenities.None;
        return !string.IsNullOrWhiteSpace(value)
               && !value.Contains(',')
               && !int.TryParse(value, out _)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out amenity)
               && amenity != LotAmenities.None
               && Enum.IsDefined(amenity);
    }

    /// <summary>Supported vehicle type by name only (only "Car": the system supports cars only, OR-LOT-10); numbers and combined flags are rejected.</summary>
    public static bool TryParseVehicleType(string? value, out SupportedVehicleTypes vehicleType)
    {
        vehicleType = SupportedVehicleTypes.None;
        return !string.IsNullOrWhiteSpace(value)
               && !value.Contains(',')
               && !int.TryParse(value, out _)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out vehicleType)
               && vehicleType != SupportedVehicleTypes.None
               && Enum.IsDefined(vehicleType);
    }

    /// <summary>Lot status by name only (Open / Closed / Maintenance, case-insensitive).</summary>
    public static bool TryParseStatus(string? value, out ParkingLotStatus status)
    {
        status = ParkingLotStatus.Open;
        return !string.IsNullOrWhiteSpace(value)
               && !int.TryParse(value, out _)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out status)
               && Enum.IsDefined(status);
    }

    public static IReadOnlyList<string> AmenityNames(LotAmenities amenities) =>
        Enum.GetValues<LotAmenities>()
            .Where(a => a != LotAmenities.None && amenities.HasFlag(a))
            .Select(a => a.ToString())
            .ToList();

    public static IReadOnlyList<string> VehicleTypeNames(SupportedVehicleTypes types) =>
        Enum.GetValues<SupportedVehicleTypes>()
            .Where(t => t != SupportedVehicleTypes.None && types.HasFlag(t))
            .Select(t => t.ToString())
            .ToList();
}
