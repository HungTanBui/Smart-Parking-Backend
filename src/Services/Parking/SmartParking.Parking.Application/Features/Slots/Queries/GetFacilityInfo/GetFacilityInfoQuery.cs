using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;

/// <summary>
/// Overview of one lot for the 3D viewer. Without <paramref name="LotId"/> it is the default lot (the oldest one =
/// the seeded 3D lot), as before. With a lotId, a missing or deactivated lot gives 404.
/// </summary>
public record GetFacilityInfoQuery(string? LotId = null) : IRequest<ParkingFacilityInfoDto>
{
    public GetFacilityInfoQuery(Guid? lotId) : this(lotId?.ToString()) { }
}

/// <summary>
/// Xử lý truy vấn lấy toàn bộ thông tin cơ sở hạ tầng bãi xe, số tầng, số ô đỗ và trạng thái hoạt động hiện tại.
/// </summary>
public class GetFacilityInfoHandler : IRequestHandler<GetFacilityInfoQuery, ParkingFacilityInfoDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;

    public GetFacilityInfoHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
    }

    /// <summary>
    /// Aggregates parking facility information, slot availability/occupancy/maintenance counts, and per-floor summaries.
    /// </summary>
    /// <param name="request">The query containing an optional lot identifier or code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The aggregated <see cref="ParkingFacilityInfoDto"/> for the requested or default parking lot.</returns>
    public async Task<ParkingFacilityInfoDto> Handle(GetFacilityInfoQuery request, CancellationToken cancellationToken)
    {
        var search = request.LotId?.Trim();
        var useDefaultLot = string.IsNullOrEmpty(search);
        var lot = await _lotRepository.GetFacilitySummaryAsync(search, cancellationToken);
        if (lot == null && (string.Equals(search, "lot-central", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(search, "central", StringComparison.OrdinalIgnoreCase)))
        {
            lot = await _lotRepository.GetFacilitySummaryAsync("bai-xe-nguyen-hue", cancellationToken);
        }

        if (lot == null || !lot.IsActive)
        {
            throw new KeyNotFoundException(useDefaultLot
                ? "Không tìm thấy thông tin bãi đỗ xe trong cơ sở dữ liệu."
                : ErrorCodes.MSG_LOT_NOT_FOUND);
        }

        var floorCounts = await _slotRepository.GetStatusCountsByFloorsAsync(new[] { lot.Id }, cancellationToken);
        return BuildFacilityInfoDto(lot, floorCounts);
    }

    /// <summary>
    /// Builds a <see cref="ParkingFacilityInfoDto"/> from a loaded lot entity and pre-aggregated per-floor slot counts.
    /// </summary>
    /// <param name="lot">Parking lot entity with its floor collection populated.</param>
    /// <param name="floorCounts">Per-floor slot status counts (may contain rows for multiple lots).</param>
    /// <returns>A populated <see cref="ParkingFacilityInfoDto"/> instance.</returns>
    internal static ParkingFacilityInfoDto BuildFacilityInfoDto(
        ParkingLot lot,
        IReadOnlyList<FloorSlotCounts> floorCounts)
    {
        var lotFloorRows = floorCounts.Where(f => f.ParkingLotId == lot.Id).ToList();
        var byFloor = lotFloorRows.ToDictionary(f => f.FloorId);

        var totalSlotsFromDb = lotFloorRows.Sum(f => f.Total);
        var penaltySlotCount = lotFloorRows.Sum(f => f.PenaltySlotCount);
        var availablePenaltySlotCount = lotFloorRows.Sum(f => f.AvailablePenaltySlotCount);
        var totalCapacity = (totalSlotsFromDb > 0 || penaltySlotCount > 0) ? totalSlotsFromDb : lot.TotalCapacity;
        var availableCount = lotFloorRows.Sum(f => f.Available);
        var occupiedCount = lotFloorRows.Sum(f => f.Occupied);
        var reservedCount = lotFloorRows.Sum(f => f.Reserved);
        var maintenanceCount = lotFloorRows.Sum(f => f.Maintenance);
        var unavailableCount = lotFloorRows.Sum(f => f.Unavailable);

        var floorSummaries = lot.Floors
            .OrderBy(f => f.FloorNumber)
            .Select(f =>
            {
                byFloor.TryGetValue(f.Id, out var counts);
                return new ParkingFloorSummaryDto(
                    f.FloorNumber,
                    f.Name,
                    counts?.Total ?? 0,
                    counts?.Available ?? 0
                );
            })
            .ToList();

        var hasCoordinates = lot.Latitude != 0m || lot.Longitude != 0m;
        return new ParkingFacilityInfoDto(
            lot.Id,
            lot.Code,
            lot.Name,
            lot.Address,
            lot.TotalFloors,
            totalCapacity,
            availableCount,
            occupiedCount,
            reservedCount,
            maintenanceCount,
            lot.Width,
            lot.Depth,
            lot.FloorHeight,
            floorSummaries,
            // Tọa độ decimal (Sprint3); (0, 0) = chưa cấu hình trên DB cũ → trả null như trước
            hasCoordinates ? (double)lot.Latitude : null,
            hasCoordinates ? (double)lot.Longitude : null,
            unavailableCount,
            penaltySlotCount,
            availablePenaltySlotCount
        );
    }
}
