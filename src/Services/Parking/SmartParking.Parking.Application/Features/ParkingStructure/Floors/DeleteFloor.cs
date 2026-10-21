using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Floors;

/// <summary>
/// Soft-deletes a floor and its zones. Only allowed when the floor has no active slot left (409 otherwise);
/// deleted slots and their history are kept.
/// </summary>
public record DeleteFloorCommand(Guid LotId, Guid FloorId, Guid AdminId) : IRequest<Unit>;

public class DeleteFloorHandler : IRequestHandler<DeleteFloorCommand, Unit>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteFloorHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingZoneRepository zones,
        IParkingSlotRepository slots,
        IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(DeleteFloorCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var floor = await _floors.GetAsync(lot.Id, request.FloorId, cancellationToken)
            ?? throw StructureRules.FloorNotFound();

        if (await _slots.CountByFloorAsync(floor.Id, cancellationToken) > 0)
        {
            throw new ConflictException(ParkingStructureMessages.FloorHasActiveSlots);
        }

        foreach (var zone in await _zones.GetByFloorAsync(floor.Id, cancellationToken))
        {
            zone.Deactivate();
        }

        floor.Deactivate();

        var floorCount = await _floors.CountByLotAsync(lot.Id, cancellationToken) - 1;
        var slotCount = await _slots.CountByLotAsync(lot.Id, cancellationToken);
        lot.RecordStructureChange(floorCount, slotCount, request.AdminId);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
