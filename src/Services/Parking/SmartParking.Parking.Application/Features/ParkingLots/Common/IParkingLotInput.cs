namespace SmartParking.Parking.Application.Features.ParkingLots.Common;

/// <summary>Editable lot fields shared by the create and update commands (raw values from the request).</summary>
public interface IParkingLotInput
{
    string? Name { get; }
    string? Address { get; }
    string? Description { get; }
    decimal? Latitude { get; }
    decimal? Longitude { get; }
    decimal? EntranceLatitude { get; }
    decimal? EntranceLongitude { get; }
    bool Is24Hours { get; }

    /// <summary>Local time "HH:mm"; required when <see cref="Is24Hours"/> is false.</summary>
    string? OpenTime { get; }

    /// <summary>Local time "HH:mm"; earlier than <see cref="OpenTime"/> means the lot closes after midnight.</summary>
    string? CloseTime { get; }

    string? ContactPhone { get; }
    decimal? HeightLimitMeters { get; }
    bool IsCovered { get; }
    IReadOnlyList<string>? Amenities { get; }

    /// <summary>Defaults to 1000 m when null.</summary>
    int? SearchRadiusMeters { get; }

    /// <summary>Defaults to ["Car"] when null or empty.</summary>
    IReadOnlyList<string>? SupportedVehicleTypes { get; }
}
