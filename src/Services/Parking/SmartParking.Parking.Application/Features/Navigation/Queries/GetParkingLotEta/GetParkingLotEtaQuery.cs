using MediatR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;

public record GetParkingLotEtaQuery(
    Guid ParkingLotId,
    double OriginLatitude,
    double OriginLongitude,
    string? Mode = "driving"
) : IRequest<ParkingLotEtaResponseDto>;
