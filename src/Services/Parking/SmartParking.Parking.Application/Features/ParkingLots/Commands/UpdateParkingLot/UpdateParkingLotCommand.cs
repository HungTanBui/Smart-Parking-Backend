using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.UpdateParkingLot;

/// <summary>Full update of the editable fields (PUT). The lot code cannot be changed.</summary>
public record UpdateParkingLotCommand(
    Guid LotId,
    Guid AdminId,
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
