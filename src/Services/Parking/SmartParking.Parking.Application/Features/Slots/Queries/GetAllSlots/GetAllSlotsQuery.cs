using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;

public record GetAllSlotsQuery(int? FloorNumber = null) : IRequest<IEnumerable<ParkingSlotDto>>;

public class GetAllSlotsHandler : IRequestHandler<GetAllSlotsQuery, IEnumerable<ParkingSlotDto>>
{
    private readonly IParkingSlotRepository _slotRepository;

    public GetAllSlotsHandler(IParkingSlotRepository slotRepository)
    {
        _slotRepository = slotRepository;
    }

    public async Task<IEnumerable<ParkingSlotDto>> Handle(GetAllSlotsQuery request, CancellationToken cancellationToken)
    {
        IEnumerable<ParkingSlot> slots;
        if (request.FloorNumber.HasValue)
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
