using MediatR;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

/// <param name="Search">Name or address, ignoring case and Vietnamese accents ("da nang" finds "Đà Nẵng").</param>
/// <param name="Status">"Open", "Closed" or "Maintenance"; empty = all.</param>
/// <param name="IncludeInactive">Only honored when <paramref name="CallerIsAdmin"/> is true.</param>
public record GetParkingLotsQuery(
    string? Search,
    string? Status,
    bool IncludeInactive,
    int Page,
    int PageSize,
    bool CallerIsAdmin
) : IRequest<PagedResult<ParkingLotDto>>;
