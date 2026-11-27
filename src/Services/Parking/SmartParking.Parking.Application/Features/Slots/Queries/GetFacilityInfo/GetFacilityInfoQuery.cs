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
        ParkingLot? lot = null;
        List<ParkingSlot> allSlots;

        if (!string.IsNullOrWhiteSpace(request.LotId))
        {
            var search = request.LotId.Trim();
            if (Guid.TryParse(search, out var lotGuid))
            {
                lot = await _lotRepository.GetSummaryAsync(lotGuid, cancellationToken);
            }
            if (lot == null)
            {
                lot = await _lotRepository.GetByCodeAsync(search, cancellationToken);
            }
            if (lot == null && (search.Equals("lot-central", StringComparison.OrdinalIgnoreCase) || search.Equals("central", StringComparison.OrdinalIgnoreCase)))
            {
                lot = await _lotRepository.GetByCodeAsync("bai-xe-nguyen-hue", cancellationToken);
            }

            if (lot == null || !lot.IsActive)
            {
                throw new KeyNotFoundException(ErrorCodes.MSG_LOT_NOT_FOUND);
            }

            allSlots = (await _slotRepository.GetSlotsOfLotAsync(lot.Id, null, cancellationToken)).ToList();
        }
        else
        {
            var lots = await _lotRepository.GetAllAsync(cancellationToken);
            lot = lots.FirstOrDefault();

            if (lot == null)
            {
                throw new KeyNotFoundException("Không tìm thấy thông tin bãi đỗ xe trong cơ sở dữ liệu.");
            }

            allSlots = (await _slotRepository.GetAllSlotsAsync(cancellationToken)).ToList();
        }

        var fullLot = await _lotRepository.GetFullFacilityDetailsAsync(lot.Id, cancellationToken) ?? lot;

        // Effective status: free slots of a floor under maintenance are not available, and expired holds revert to Available
        var nowUtc = DateTime.UtcNow;
        var totalCapacity = allSlots.Count > 0 ? allSlots.Count : lot.TotalCapacity;
        var availableCount = allSlots.Count(s => s.GetEffectiveStatus(nowUtc) == SlotStatus.Available);
        var occupiedCount = allSlots.Count(s => s.GetEffectiveStatus(nowUtc) == SlotStatus.Occupied);
        var reservedCount = allSlots.Count(s => s.GetEffectiveStatus(nowUtc) == SlotStatus.Reserved);
        var maintenanceCount = allSlots.Count(s => s.GetEffectiveStatus(nowUtc) == SlotStatus.Maintenance);
        var unavailableCount = allSlots.Count(s => s.GetEffectiveStatus(nowUtc) == SlotStatus.Unavailable);

        var floorSummaries = fullLot.Floors.OrderBy(f => f.FloorNumber).Select(f =>
        {
            var floorSlots = allSlots.Where(s => s.FloorId == f.Id).ToList();
            return new ParkingFloorSummaryDto(
                f.FloorNumber,
                f.Name,
                floorSlots.Count,
                floorSlots.Count(s => s.GetEffectiveStatus(nowUtc) == SlotStatus.Available)
            );
        }).ToList();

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
            unavailableCount
        );
    }
}
