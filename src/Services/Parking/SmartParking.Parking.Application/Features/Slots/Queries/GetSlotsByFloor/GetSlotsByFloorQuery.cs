using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetSlotsByFloor;

public record GetSlotsByFloorQuery(Guid FloorId) : IRequest<IEnumerable<ParkingSlotDto>>;

public class GetSlotsByFloorHandler : IRequestHandler<GetSlotsByFloorQuery, IEnumerable<ParkingSlotDto>>
{
    private readonly IParkingSlotRepository _slotRepository;

    public GetSlotsByFloorHandler(IParkingSlotRepository slotRepository)
    {
        _slotRepository = slotRepository;
    }

    public async Task<IEnumerable<ParkingSlotDto>> Handle(GetSlotsByFloorQuery request, CancellationToken cancellationToken)
    {
        var slots = await _slotRepository.GetSlotsByFloorAsync(request.FloorId, cancellationToken);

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
