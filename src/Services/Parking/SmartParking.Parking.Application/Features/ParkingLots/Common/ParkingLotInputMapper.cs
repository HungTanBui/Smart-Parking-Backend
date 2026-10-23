using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.ParkingLots.Common;

/// <summary>Turns validated request fields into normalized domain values.</summary>
public static class ParkingLotInputMapper
{
    public static ParkingLotDetails ToDetails(IParkingLotInput input)
    {
        TimeOnly? open = null, close = null;
        if (!input.Is24Hours)
        {
            ParkingLotFieldParser.TryParseTime(input.OpenTime, out var o);
            ParkingLotFieldParser.TryParseTime(input.CloseTime, out var c);
            open = o;
            close = c;
        }

        var amenities = LotAmenities.None;
        foreach (var value in input.Amenities ?? [])
        {
            if (ParkingLotFieldParser.TryParseAmenity(value, out var amenity))
            {
                amenities |= amenity;
            }
        }

        var vehicleTypes = SupportedVehicleTypes.None;
        foreach (var value in input.SupportedVehicleTypes ?? [])
        {
            if (ParkingLotFieldParser.TryParseVehicleType(value, out var vehicleType))
            {
                vehicleTypes |= vehicleType;
            }
        }

        if (vehicleTypes == SupportedVehicleTypes.None)
        {
            vehicleTypes = SupportedVehicleTypes.Car;
        }

        return new ParkingLotDetails(
            Name: TextNormalizer.CollapseSpaces(input.Name)!,
            Address: TextNormalizer.CollapseSpaces(input.Address)!,
            Description: string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            Latitude: input.Latitude!.Value,
            Longitude: input.Longitude!.Value,
            EntranceLatitude: input.EntranceLatitude,
            EntranceLongitude: input.EntranceLongitude,
            Is24Hours: input.Is24Hours,
            OpenTime: open,
            CloseTime: close,
            ContactPhone: TextNormalizer.NormalizePhone(input.ContactPhone),
            HeightLimitMeters: input.HeightLimitMeters,
            IsCovered: input.IsCovered,
            Amenities: amenities,
            SearchRadiusMeters: input.SearchRadiusMeters ?? ParkingLot.DefaultSearchRadiusMeters,
            SupportedVehicleTypes: vehicleTypes);
    }
}
