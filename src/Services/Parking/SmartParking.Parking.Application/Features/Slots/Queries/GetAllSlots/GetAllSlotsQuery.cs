using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;

public record GetAllSlotsQuery(int? FloorNumber = null, string? LotId = null) : IRequest<IEnumerable<ParkingSlotDto>>;

public class GetAllSlotsHandler : IRequestHandler<GetAllSlotsQuery, IEnumerable<ParkingSlotDto>>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IParkingLotRepository? _lotRepository;

    public GetAllSlotsHandler(IParkingSlotRepository slotRepository, IParkingLotRepository? lotRepository = null)
    {
        _slotRepository = slotRepository;
        _lotRepository = lotRepository;
    }

    public async Task<IEnumerable<ParkingSlotDto>> Handle(GetAllSlotsQuery request, CancellationToken cancellationToken)
    {
        IEnumerable<ParkingSlot> slots;
        if (!string.IsNullOrWhiteSpace(request.LotId) && _lotRepository != null)
        {
            var lots = (await _lotRepository.GetAllAsync(cancellationToken)).ToList();
            var search = request.LotId.Trim();
            ParkingLot? lot = null;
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

            if (lot != null)
            {
                var lotSlots = await _slotRepository.GetSlotsByLotAsync(lot.Id, cancellationToken);
                if (request.FloorNumber.HasValue)
                {
                    lotSlots = lotSlots.Where(s => s.Floor != null && s.Floor.FloorNumber == request.FloorNumber.Value);
                }
                slots = lotSlots;
            }
            else
            {
                slots = request.FloorNumber.HasValue
                    ? await _slotRepository.GetSlotsByFloorNumberAsync(request.FloorNumber.Value, cancellationToken)
                    : await _slotRepository.GetAllSlotsAsync(cancellationToken);
            }
        }
        else if (request.FloorNumber.HasValue)
        {
            slots = await _slotRepository.GetSlotsByFloorNumberAsync(request.FloorNumber.Value, cancellationToken);
        }
        else
        {
            slots = await _slotRepository.GetAllSlotsAsync(cancellationToken);
        }

        return slots.Select(s => new ParkingSlotDto(
            s.Id,
            s.SlotCode,
            s.FloorId,
            s.ZoneId,
            s.Zone?.ZoneCode ?? string.Empty,
            s.Zone?.ZoneName ?? string.Empty,
            s.SlotNumber,
            s.Status,
            s.SlotType,
            s.IsNearElevator,
            s.PositionX,
            s.PositionY,
            s.PositionZ,
            s.RotationY,
            s.CurrentPlateNumber,
            s.ReservedByUserId,
            s.ReservedUntil,
            s.LastStatusChangedAt
        ));
    }
}
