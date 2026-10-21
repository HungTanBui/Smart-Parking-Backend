using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;

public record GetFacilityInfoQuery(string? LotId = null) : IRequest<ParkingFacilityInfoDto>;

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

    public async Task<ParkingFacilityInfoDto> Handle(GetFacilityInfoQuery request, CancellationToken cancellationToken)
    {
        var lots = (await _lotRepository.GetAllAsync(cancellationToken)).ToList();
        ParkingLot? lot = null;

        if (!string.IsNullOrWhiteSpace(request.LotId))
        {
            var search = request.LotId.Trim();
            if (Guid.TryParse(search, out var lotGuid))
            {
                lot = lots.FirstOrDefault(l => l.Id == lotGuid);
            }
            if (lot == null)
            {
                lot = lots.FirstOrDefault(l => string.Equals(l.Code, search, StringComparison.OrdinalIgnoreCase));
            }
            if (lot == null && (search.Equals("lot-central", StringComparison.OrdinalIgnoreCase) || search.Equals("central", StringComparison.OrdinalIgnoreCase)))
            {
                lot = lots.FirstOrDefault(l => l.Code == "bai-xe-nguyen-hue");
            }
        }

        lot ??= lots.FirstOrDefault();

        if (lot == null)
        {
            throw new KeyNotFoundException("Không tìm thấy thông tin bãi đỗ xe trong cơ sở dữ liệu.");
        }

        var fullLot = await _lotRepository.GetFullFacilityDetailsAsync(lot.Id, cancellationToken) ?? lot;
        
        List<Domain.Entities.ParkingSlot> allSlots;
        if (!string.IsNullOrWhiteSpace(request.LotId))
        {
            allSlots = (await _slotRepository.GetSlotsByLotAsync(lot.Id, cancellationToken)).ToList();
            if (allSlots.Count == 0)
            {
                allSlots = (await _slotRepository.GetAllSlotsAsync(cancellationToken)).Where(s => s.ParkingLotId == lot.Id).ToList();
            }
        }
        else
        {
            allSlots = (await _slotRepository.GetAllSlotsAsync(cancellationToken)).ToList();
        }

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
            floorSummaries
        );
    }
}
