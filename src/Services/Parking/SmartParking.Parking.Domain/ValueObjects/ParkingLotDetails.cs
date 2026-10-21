using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>
/// Editable information of a parking lot (SRS 3.2.1, 3.7.2, OR-LOT-01), already validated and normalized
/// by the Application layer. Capacity and occupancy are not here: they are computed from the slots.
/// </summary>
public sealed record ParkingLotDetails(
    string Name,
    string Address,
    string? Description,
    decimal Latitude,
    decimal Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude,
    bool Is24Hours,
    TimeOnly? OpenTime,
    TimeOnly? CloseTime,
    string? ContactPhone,
    decimal? HeightLimitMeters,
    bool IsCovered,
    LotAmenities Amenities,
    int SearchRadiusMeters,
    SupportedVehicleTypes SupportedVehicleTypes);
