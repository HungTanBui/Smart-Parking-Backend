using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Floors;

/// <summary>Active floors of a lot (public; a deactivated lot is only visible to admins).</summary>
public record GetFloorsQuery(Guid LotId, bool CallerIsAdmin) : IRequest<IReadOnlyList<FloorDto>>;

public record GetFloorByIdQuery(Guid LotId, Guid FloorId, bool CallerIsAdmin) : IRequest<FloorDto>;

public class FloorQueriesHandler :
    IRequestHandler<GetFloorsQuery, IReadOnlyList<FloorDto>>,
    IRequestHandler<GetFloorByIdQuery, FloorDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;

    public FloorQueriesHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingZoneRepository zones,
        IParkingSlotRepository slots)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
    }

    public async Task<IReadOnlyList<FloorDto>> Handle(GetFloorsQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var floors = await _floors.GetByLotAsync(request.LotId, cancellationToken);
        return await ToDtosAsync(request.LotId, floors, cancellationToken);
    }

    public async Task<FloorDto> Handle(GetFloorByIdQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var floor = await _floors.GetAsync(request.LotId, request.FloorId, cancellationToken)
            ?? throw StructureRules.FloorNotFound();
        return (await ToDtosAsync(request.LotId, [floor], cancellationToken))[0];
    }

    private async Task<IReadOnlyList<FloorDto>> ToDtosAsync(
        Guid lotId, IReadOnlyList<Domain.Entities.ParkingFloor> floors, CancellationToken cancellationToken)
    {
        var zones = await _zones.GetByLotAsync(lotId, cancellationToken);
        var slotsPerZone = await _slots.CountByZoneOfLotAsync(lotId, cancellationToken);

        return floors.Select(f =>
        {
            var floorZones = zones.Where(z => z.FloorId == f.Id).ToList();
            var slotCount = floorZones.Sum(z => slotsPerZone.GetValueOrDefault(z.Id));
            return FloorDto.From(f, floorZones.Count, slotCount);
        }).ToList();
    }
}
