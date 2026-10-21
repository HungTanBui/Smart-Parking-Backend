using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Floors;

/// <param name="SlotPrefix">Prefix of the slot codes; defaults like the seed (0 -> "G", 1 -> "1", -1 -> "B1"). Cannot be changed later.</param>
/// <param name="Elevation">Meters; defaults to floorNumber × the lot's floor height.</param>
public record CreateFloorCommand(
    Guid LotId,
    Guid AdminId,
    int? FloorNumber,
    string? Name,
    string? ShortName,
    string? SlotPrefix,
    float? Elevation,
    bool IsRooftop
) : IRequest<FloorDto>;

public class CreateFloorCommandValidator : AbstractValidator<CreateFloorCommand>
{
    public CreateFloorCommandValidator()
    {
        RuleFor(x => x.FloorNumber)
            .NotNull().WithMessage(ParkingStructureMessages.FloorNumberInvalid)
            .InclusiveBetween(StructureRules.MinFloorNumber, StructureRules.MaxFloorNumber).WithMessage(ParkingStructureMessages.FloorNumberInvalid);

        FloorFieldRules.Apply(this, x => x.Name, x => x.ShortName, x => x.Elevation);

        RuleFor(x => x.SlotPrefix)
            .Must(StructureRules.IsValidCodePart)
            .When(x => !string.IsNullOrWhiteSpace(x.SlotPrefix))
            .WithMessage(ParkingStructureMessages.SlotPrefixInvalid);
    }
}

public class CreateFloorHandler : IRequestHandler<CreateFloorCommand, FloorDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public CreateFloorHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<FloorDto> Handle(CreateFloorCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var number = request.FloorNumber!.Value;

        if (await _floors.FloorNumberExistsAsync(lot.Id, number, null, cancellationToken))
        {
            throw new ConflictException(ParkingStructureMessages.FloorNumberExists);
        }

        var floor = ParkingFloor.Create(
            lot.Id,
            number,
            request.Name!,
            string.IsNullOrWhiteSpace(request.ShortName) ? StructureRules.DefaultShortName(number) : request.ShortName,
            string.IsNullOrWhiteSpace(request.SlotPrefix) ? StructureRules.DefaultSlotPrefix(number) : request.SlotPrefix.Trim().ToUpperInvariant(),
            request.Elevation ?? number * lot.FloorHeight,
            request.IsRooftop);

        await _floors.AddAsync(floor, cancellationToken);

        var floorCount = await _floors.CountByLotAsync(lot.Id, cancellationToken) + 1;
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

        return FloorDto.From(floor, 0, 0);
    }
}
