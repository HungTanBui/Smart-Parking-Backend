using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;

public record GetFacilityInfoQuery : IRequest<ParkingFacilityInfoDto>;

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
    /// Thực thi tổng hợp thông tin bãi xe, thống kê ô đỗ trống/đang đỗ/bảo trì và danh sách các tầng.
    /// </summary>
    public async Task<ParkingFacilityInfoDto> Handle(GetFacilityInfoQuery request, CancellationToken cancellationToken)
    {
        var lots = await _lotRepository.GetAllAsync(cancellationToken);
        var lot = lots.FirstOrDefault();

        if (lot == null)
        {
            throw new KeyNotFoundException("Không tìm thấy thông tin bãi đỗ xe trong cơ sở dữ liệu.");
        }

        var fullLot = await _lotRepository.GetFullFacilityDetailsAsync(lot.Id, cancellationToken) ?? lot;
        var allSlots = (await _slotRepository.GetAllSlotsAsync(cancellationToken)).ToList();

        var totalCapacity = allSlots.Count > 0 ? allSlots.Count : lot.TotalCapacity;
        var availableCount = allSlots.Count(s => s.Status == SlotStatus.Available);
        var occupiedCount = allSlots.Count(s => s.Status == SlotStatus.Occupied);
        var reservedCount = allSlots.Count(s => s.Status == SlotStatus.Reserved);
        var maintenanceCount = allSlots.Count(s => s.Status == SlotStatus.Maintenance);

        var floorSummaries = fullLot.Floors.OrderBy(f => f.FloorNumber).Select(f =>
        {
            var floorSlots = allSlots.Where(s => s.FloorId == f.Id).ToList();
            return new ParkingFloorSummaryDto(
                f.FloorNumber,
                f.Name,
                floorSlots.Count,
                floorSlots.Count(s => s.Status == SlotStatus.Available)
            );
        }).ToList();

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
            lot.Latitude,
            lot.Longitude
        );
    }
}
