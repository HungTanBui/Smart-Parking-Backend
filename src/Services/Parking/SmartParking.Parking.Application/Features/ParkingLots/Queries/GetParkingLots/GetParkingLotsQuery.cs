using MediatR;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

/// <param name="Search">Name or address, ignoring case and Vietnamese accents ("da nang" finds "Đà Nẵng").</param>
/// <param name="Status">"Open", "Closed" or "Maintenance"; empty = all.</param>
/// <param name="IncludeInactive">Only honored when <paramref name="CallerIsAdmin"/> is true.</param>
/// <param name="UserLatitude">User's latitude for distance calculation/sorting.</param>
/// <param name="UserLongitude">User's longitude for distance calculation/sorting.</param>
/// <param name="RadiusMeters">Filter lots within this radius (in meters) from user coordinates.</param>
/// <param name="MinPrice">Filter lots with effective hourly price >= minPrice (VND).</param>
/// <param name="MaxPrice">Filter lots with effective hourly price <= maxPrice (VND).</param>
/// <param name="HasAvailableSlots">Filter lots that have available slots (true) or are full (false).</param>
/// <param name="HasEvCharging">Filter lots with EV charging stations (amenity or EV slots).</param>
/// <param name="SortBy">Sort by: "distance", "price", "available", "name".</param>
/// <param name="SortOrder">Sort order: "asc" or "desc".</param>
/// <param name="ManagerId">Only the lots of this manager ("my lots", inactive ones included).</param>
public record GetParkingLotsQuery(
    string? Search = null,
    string? Status = null,
    bool IncludeInactive = false,
    int Page = 1,
    int PageSize = 20,
    bool CallerIsAdmin = false,
    double? UserLatitude = null,
    double? UserLongitude = null,
    double? RadiusMeters = null,
    long? MinPrice = null,
    long? MaxPrice = null,
    bool? HasAvailableSlots = null,
    bool? HasEvCharging = null,
    string? SortBy = null,
    string? SortOrder = null,
    Guid? ManagerId = null
) : IRequest<PagedResult<ParkingLotDto>>
{
    public bool HasAdvancedFiltersOrSort =>
        RadiusMeters.HasValue
        || MinPrice.HasValue
        || MaxPrice.HasValue
        || HasAvailableSlots.HasValue
        || HasEvCharging.HasValue
        || !string.IsNullOrWhiteSpace(SortBy)
        || (UserLatitude.HasValue && UserLongitude.HasValue);
}
