using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Floors;

/// <summary>Full update of a floor. The slot prefix cannot change (it is part of the existing slot codes).</summary>
public record UpdateFloorCommand(
    Guid LotId,
    Guid FloorId,
    Guid AdminId,
    int? FloorNumber,
    string? Name,
    string? ShortName,
    float? Elevation,
    bool IsRooftop
) : IRequest<FloorDto>;

public class UpdateFloorCommandValidator : AbstractValidator<UpdateFloorCommand>
{
    public UpdateFloorCommandValidator()
    {
        RuleFor(x => x.FloorNumber)
            .NotNull().WithMessage(ParkingStructureMessages.FloorNumberInvalid)
            .InclusiveBetween(StructureRules.MinFloorNumber, StructureRules.MaxFloorNumber).WithMessage(ParkingStructureMessages.FloorNumberInvalid);

        FloorFieldRules.Apply(this, x => x.Name, x => x.ShortName, x => x.Elevation);
    }
}

public class UpdateFloorHandler : IRequestHandler<UpdateFloorCommand, FloorDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateFloorHandler(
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

    public async Task<FloorDto> Handle(UpdateFloorCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var floor = await _floors.GetAsync(lot.Id, request.FloorId, cancellationToken)
            ?? throw StructureRules.FloorNotFound();
        var number = request.FloorNumber!.Value;

        if (number != floor.FloorNumber &&
            await _floors.FloorNumberExistsAsync(lot.Id, number, floor.Id, cancellationToken))
        {
            throw new ConflictException(ParkingStructureMessages.FloorNumberExists);
        }

        floor.Update(
            number,
            request.Name!,
            string.IsNullOrWhiteSpace(request.ShortName) ? StructureRules.DefaultShortName(number) : request.ShortName,
            request.Elevation ?? floor.Elevation,
            request.IsRooftop);

        var floorCount = await _floors.CountByLotAsync(lot.Id, cancellationToken);
        var slotCount = await _slots.CountByLotAsync(lot.Id, cancellationToken);
        lot.RecordStructureChange(floorCount, slotCount, request.AdminId);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(ParkingStructureMessages.FloorNumberExists);
        }

        var zones = await _zones.GetByFloorAsync(floor.Id, cancellationToken);
        return FloorDto.From(floor, zones.Count, await _slots.CountByFloorAsync(floor.Id, cancellationToken));
    }
}
