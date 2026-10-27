using MediatR;
using SmartParking.Parking.Application.Common.Geo;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

public class GetParkingLotsHandler : IRequestHandler<GetParkingLotsQuery, PagedResult<ParkingLotDto>>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;

    public GetParkingLotsHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
    }

    public async Task<PagedResult<ParkingLotDto>> Handle(GetParkingLotsQuery request, CancellationToken cancellationToken)
    {
        ParkingLotStatus? status = ParkingLotFieldParser.TryParseStatus(request.Status, out var parsed) ? parsed : null;
        var search = TextNormalizer.CollapseSpaces(request.Search);

        var criteria = new ParkingLotSearchCriteria(
            Search: string.IsNullOrEmpty(search) ? null : search,
            Status: status,
            IncludeInactive: request.CallerIsAdmin && request.IncludeInactive,
            Page: request.Page,
            PageSize: request.PageSize,
            UserLatitude: request.UserLatitude,
            UserLongitude: request.UserLongitude,
            RadiusMeters: request.RadiusMeters,
            MinPrice: request.MinPrice,
            MaxPrice: request.MaxPrice,
            HasAvailableSlots: request.HasAvailableSlots,
            HasEvCharging: request.HasEvCharging,
            SortBy: request.SortBy,
            SortOrder: request.SortOrder,
            ManagerId: request.ManagerId);

        var now = DateTime.UtcNow;

        // Fast path: Khi không có lọc nâng cao (giá, bán kính, chỗ trống, EV) và không có sắp xếp đặc biệt
        if (!request.HasAdvancedFiltersOrSort)
        {
            var (lots, total) = await _lotRepository.SearchAsync(criteria, cancellationToken);
            var lotIds = lots.Select(l => l.Id).ToList();

            var counts = await _slotRepository.GetStatusCountsByLotsAsync(lotIds, cancellationToken);
            var policies = await _pricingRepository.GetEffectivePoliciesByLotsAsync(lotIds, now, cancellationToken);
            var evLots = await _slotRepository.GetLotIdsWithEvSlotsAsync(lotIds, cancellationToken);

            var items = lots.Select(l =>
            {
                var isEv = l.Amenities.HasFlag(LotAmenities.EvCharging) || evLots.Contains(l.Id);
                var hourlyPrice = policies.GetValueOrDefault(l.Id)?.HourlyPrice;

                return ParkingLotDto.From(
                    l,
                    counts.GetValueOrDefault(l.Id),
                    request.CallerIsAdmin,
                    hourlyPrice: hourlyPrice,
                    hasEvCharging: isEv);
            }).ToList();

            return new PagedResult<ParkingLotDto>(items, request.Page, request.PageSize, total);
        }

        // Advanced path: Lọc và sắp xếp theo khoảng cách, giá, chỗ trống, EV
        var matchingLots = await _lotRepository.SearchMatchingAsync(criteria, cancellationToken);
        var allLotIds = matchingLots.Select(l => l.Id).ToList();

        var allCounts = await _slotRepository.GetStatusCountsByLotsAsync(allLotIds, cancellationToken);
        var allPolicies = await _pricingRepository.GetEffectivePoliciesByLotsAsync(allLotIds, now, cancellationToken);
        var allEvLots = await _slotRepository.GetLotIdsWithEvSlotsAsync(allLotIds, cancellationToken);

        // Chuẩn bị dữ liệu enriched cho từng bãi
        var enriched = matchingLots.Select(lot =>
        {
            var counts = allCounts.GetValueOrDefault(lot.Id) ?? LotSlotCounts.Empty;
            var policy = allPolicies.GetValueOrDefault(lot.Id);
            var isEv = lot.Amenities.HasFlag(LotAmenities.EvCharging) || allEvLots.Contains(lot.Id);

            double? distanceMeters = null;
            string? distanceText = null;

            if (request.UserLatitude.HasValue && request.UserLongitude.HasValue && (lot.Latitude != 0 || lot.Longitude != 0))
            {
                distanceMeters = Math.Round(GeoDistanceCalculator.CalculateDistanceMeters(
                    request.UserLatitude.Value,
                    request.UserLongitude.Value,
                    (double)lot.Latitude,
                    (double)lot.Longitude), 1);

                distanceText = GeoDistanceCalculator.FormatDistance(distanceMeters.Value);
            }

            return new
            {
                Lot = lot,
                Counts = counts,
                HourlyPrice = policy?.HourlyPrice,
                DistanceMeters = distanceMeters,
                DistanceText = distanceText,
                HasEvCharging = isEv,
                AvailableSlots = counts.Available
            };
        });

        // 1. Lọc theo khoảng cách / bán kính (RadiusMeters)
        if (request.RadiusMeters.HasValue)
        {
            enriched = enriched.Where(x => x.DistanceMeters.HasValue && x.DistanceMeters.Value <= request.RadiusMeters.Value);
        }

        // 2. Lọc theo giá (MinPrice & MaxPrice)
        if (request.MinPrice.HasValue)
        {
            enriched = enriched.Where(x => x.HourlyPrice.HasValue && x.HourlyPrice.Value >= request.MinPrice.Value);
        }
        if (request.MaxPrice.HasValue)
        {
            enriched = enriched.Where(x => x.HourlyPrice.HasValue && x.HourlyPrice.Value <= request.MaxPrice.Value);
        }

        // 3. Lọc theo chỗ trống (HasAvailableSlots)
        if (request.HasAvailableSlots.HasValue)
        {
            if (request.HasAvailableSlots.Value)
            {
                enriched = enriched.Where(x => x.AvailableSlots > 0);
            }
            else
            {
                enriched = enriched.Where(x => x.AvailableSlots == 0);
            }
        }

        // 4. Lọc theo trạm sạc EV (HasEvCharging)
        if (request.HasEvCharging.HasValue)
        {
            enriched = enriched.Where(x => x.HasEvCharging == request.HasEvCharging.Value);
        }

        // 5. Sắp xếp (SortBy & SortOrder)
        var sortBy = request.SortBy?.Trim().ToLowerInvariant();
        bool isDesc;
        if (!string.IsNullOrWhiteSpace(request.SortOrder))
        {
            isDesc = request.SortOrder.Trim().Equals("desc", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            isDesc = sortBy switch
            {
                "available" or "availableslots" => true,
                _ => false
            };
        }

        enriched = sortBy switch
        {
            "distance" => isDesc
                ? enriched.OrderByDescending(x => x.DistanceMeters ?? double.MinValue).ThenBy(x => x.Lot.Name)
                : enriched.OrderBy(x => x.DistanceMeters ?? double.MaxValue).ThenBy(x => x.Lot.Name),

            "price" => isDesc
                ? enriched.OrderByDescending(x => x.HourlyPrice ?? 0).ThenBy(x => x.Lot.Name)
                : enriched.OrderBy(x => x.HourlyPrice ?? long.MaxValue).ThenBy(x => x.Lot.Name),

            "available" or "availableslots" => isDesc
                ? enriched.OrderByDescending(x => x.AvailableSlots).ThenBy(x => x.Lot.Name)
                : enriched.OrderBy(x => x.AvailableSlots).ThenBy(x => x.Lot.Name),

            "name" => isDesc
                ? enriched.OrderByDescending(x => x.Lot.Name).ThenBy(x => x.Lot.Id)
                : enriched.OrderBy(x => x.Lot.Name).ThenBy(x => x.Lot.Id),

            _ => enriched.OrderBy(x => x.Lot.Name).ThenBy(x => x.Lot.Id)
        };

        var filteredList = enriched.ToList();
        var totalCount = filteredList.Count;

        var pagedItems = filteredList
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => ParkingLotDto.From(
                x.Lot,
                x.Counts,
                request.CallerIsAdmin,
                hourlyPrice: x.HourlyPrice,
                distanceMeters: x.DistanceMeters,
                distanceText: x.DistanceText,
                hasEvCharging: x.HasEvCharging))
            .ToList();

        return new PagedResult<ParkingLotDto>(pagedItems, request.Page, request.PageSize, totalCount);
    }
}
