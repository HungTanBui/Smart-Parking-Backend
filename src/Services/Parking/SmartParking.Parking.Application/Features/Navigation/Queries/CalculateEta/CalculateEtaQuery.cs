using MediatR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

public record CalculateEtaQuery(
    double OriginLatitude,
    double OriginLongitude,
    double DestinationLatitude,
    double DestinationLongitude,
    string? Mode = "driving"
) : IRequest<TravelEstimateDto>;
