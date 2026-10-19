using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;

/// <param name="Code">Optional; generated from the name when empty (no accents, lower case, hyphens, "-2", "-3"... if taken).</param>
public record CreateParkingLotCommand(
    Guid AdminId,
    string? Code,
    string? Name,
    string? Address,
    string? Description,
    decimal? Latitude,
    decimal? Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude,
    bool Is24Hours,
    string? OpenTime,
    string? CloseTime,
    string? ContactPhone,
    decimal? HeightLimitMeters,
    bool IsCovered,
    IReadOnlyList<string>? Amenities,
    int? SearchRadiusMeters,
    IReadOnlyList<string>? SupportedVehicleTypes
) : IRequest<ParkingLotDto>, IParkingLotInput;
