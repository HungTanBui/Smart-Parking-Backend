using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Slots;

// ── Queries (public; a deactivated lot is only visible to admins) ────────

public record GetZoneSlotsQuery(Guid LotId, Guid ZoneId, bool CallerIsAdmin) : IRequest<IReadOnlyList<ManagedSlotDto>>;

public record GetSlotByIdQuery(Guid LotId, Guid SlotId, bool CallerIsAdmin) : IRequest<ManagedSlotDto>;

public class SlotQueriesHandler :
    IRequestHandler<GetZoneSlotsQuery, IReadOnlyList<ManagedSlotDto>>,
    IRequestHandler<GetSlotByIdQuery, ManagedSlotDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;

    public SlotQueriesHandler(IParkingLotRepository lots, IParkingZoneRepository zones, IParkingSlotRepository slots)
    {
        _lots = lots;
        _zones = zones;
        _slots = slots;
    }

    public async Task<IReadOnlyList<ManagedSlotDto>> Handle(GetZoneSlotsQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var zone = await _zones.GetAsync(request.LotId, request.ZoneId, cancellationToken) ?? throw StructureRules.ZoneNotFound();

        var slots = await _slots.GetByZoneAsync(zone.Id, cancellationToken);
        return slots.Select(s => ManagedSlotDto.From(s, zone.ZoneCode)).ToList();
    }

    public async Task<ManagedSlotDto> Handle(GetSlotByIdQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var slot = await _slots.GetInLotAsync(request.LotId, request.SlotId, cancellationToken) ?? throw StructureRules.SlotNotFound();
        return ManagedSlotDto.From(slot, slot.Zone.ZoneCode);
    }
}

// ── Bulk create ──────────────────────────────────────────────────────────

/// <summary>
/// Creates <paramref name="Count"/> slots in a zone with generated codes in the seed format
/// "{floor prefix}-{zone code}{NN}" (e.g. "1-A05"). Without <paramref name="StartNumber"/> numbering continues after the
/// highest number ever used in the zone (deleted slots included, so codes are never reused).
/// New slots are Available, at 3D position (0, 0, 0) until the layout editor places them.
/// </summary>
public record BulkCreateSlotsCommand(Guid LotId, Guid ZoneId, Guid AdminId, int Count, int? StartNumber, string? SlotType) : IRequest<BulkCreateSlotsResult>;

public class BulkCreateSlotsCommandValidator : AbstractValidator<BulkCreateSlotsCommand>
{
    public BulkCreateSlotsCommandValidator()
    {
        RuleFor(x => x.Count)
            .InclusiveBetween(1, StructureRules.MaxBulkCount).WithMessage(ParkingStructureMessages.SlotCountInvalid);

        RuleFor(x => x.StartNumber)
            .InclusiveBetween(1, StructureRules.MaxSlotNumber).When(x => x.StartNumber.HasValue)
            .WithMessage(ParkingStructureMessages.StartNumberInvalid);

        RuleFor(x => x.SlotType)
            .Must(v => StructureRules.TryParseSlotType(v, out _))
            .When(x => x.SlotType != null)
            .WithMessage(ParkingStructureMessages.SlotTypeInvalid);
    }
}

public class BulkCreateSlotsHandler : IRequestHandler<BulkCreateSlotsCommand, BulkCreateSlotsResult>
{
    private const int MaxCodesInMessage = 5;

    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public BulkCreateSlotsHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingZoneRepository zones, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<BulkCreateSlotsResult> Handle(BulkCreateSlotsCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var zone = await _zones.GetAsync(lot.Id, request.ZoneId, cancellationToken) ?? throw StructureRules.ZoneNotFound();
        var slotType = request.SlotType == null ? SlotType.Standard : ParseSlotType(request.SlotType);

        var codePrefix = StructureRules.SlotCodePrefix(zone.Floor.SlotPrefix, zone.ZoneCode);
        var taken = (await _slots.GetCodesIncludingDeletedAsync(lot.Id, codePrefix, cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var start = request.StartNumber ?? StructureRules.HighestUsedNumber(taken, codePrefix) + 1;
        var end = start + request.Count - 1;
        if (end > StructureRules.MaxSlotNumber)
        {
            throw new BusinessRuleException(ParkingStructureMessages.SlotNumberOverflow);
        }

        var numbered = Enumerable.Range(start, request.Count)
            .Select(n => (Number: n, Code: StructureRules.SlotCode(zone.Floor.SlotPrefix, zone.ZoneCode, n)))
            .ToList();

        var conflicts = numbered.Where(x => taken.Contains(x.Code)).Select(x => x.Code).ToList();
        if (conflicts.Count > 0)
        {
            var shown = string.Join(", ", conflicts.Take(MaxCodesInMessage)) + (conflicts.Count > MaxCodesInMessage ? ", …" : string.Empty);
            throw new ConflictException(string.Format(ParkingStructureMessages.SlotCodesTaken, shown));
        }

        var created = numbered
            .Select(x => ParkingSlot.Create(lot.Id, zone.FloorId, zone.Id, x.Code, x.Number, 0f, 0f, 0f, 0f, slotType))
            .ToList();
        await _slots.AddRangeAsync(created, cancellationToken);

        var capacity = await _slots.CountByLotAsync(lot.Id, cancellationToken) + created.Count;
        lot.RecordStructureChange(await _floors.CountByLotAsync(lot.Id, cancellationToken), capacity, request.AdminId);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(ParkingStructureMessages.SlotCodeConflict);
        }

        return new BulkCreateSlotsResult(created.Select(s => ManagedSlotDto.From(s, zone.ZoneCode)).ToList(), capacity);
    }

    private static SlotType ParseSlotType(string value)
    {
        StructureRules.TryParseSlotType(value, out var slotType);
        return slotType;
    }
}

// ── Update ───────────────────────────────────────────────────────────────

/// <summary>Updates type, "near elevator" and (optionally) the 3D position of one slot. Status is changed by the slots API.</summary>
public record UpdateSlotCommand(
    Guid LotId,
    Guid SlotId,
    Guid AdminId,
    string? SlotType,
    bool IsNearElevator,
    float? PositionX,
    float? PositionY,
    float? PositionZ,
    float? RotationY
) : IRequest<ManagedSlotDto>;

public class UpdateSlotCommandValidator : AbstractValidator<UpdateSlotCommand>
{
    public UpdateSlotCommandValidator()
    {
        RuleFor(x => x.SlotType)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(ParkingStructureMessages.SlotTypeRequired)
            .Must(v => StructureRules.TryParseSlotType(v, out _)).WithMessage(ParkingStructureMessages.SlotTypeInvalid);

        RuleFor(x => x.PositionX).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
        RuleFor(x => x.PositionY).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
        RuleFor(x => x.PositionZ).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
        RuleFor(x => x.RotationY).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
    }
}

public class UpdateSlotHandler : IRequestHandler<UpdateSlotCommand, ManagedSlotDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateSlotHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<ManagedSlotDto> Handle(UpdateSlotCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var slot = await _slots.GetInLotAsync(lot.Id, request.SlotId, cancellationToken) ?? throw StructureRules.SlotNotFound();
        StructureRules.TryParseSlotType(request.SlotType, out var slotType);

        slot.UpdateLayout(slotType, request.IsNearElevator, request.PositionX, request.PositionY, request.PositionZ, request.RotationY);
        lot.RecordStructureChange(
            await _floors.CountByLotAsync(lot.Id, cancellationToken),
            await _slots.CountByLotAsync(lot.Id, cancellationToken),
            request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ManagedSlotDto.From(slot, slot.Zone.ZoneCode);
    }
}

// ── Delete (soft) ────────────────────────────────────────────────────────

/// <summary>
/// Soft-deletes a slot (hidden everywhere, code and status history kept).
/// Occupied or Reserved slots cannot be deleted (OR-LOT-03) → 409.
/// </summary>
public record DeleteSlotCommand(Guid LotId, Guid SlotId, Guid AdminId) : IRequest<Unit>;

public class DeleteSlotHandler : IRequestHandler<DeleteSlotCommand, Unit>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteSlotHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(DeleteSlotCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var slot = await _slots.GetInLotAsync(lot.Id, request.SlotId, cancellationToken) ?? throw StructureRules.SlotNotFound();

        if (slot.IsInUse)
        {
            throw new ConflictException(ParkingStructureMessages.SlotInUse);
        }

        var capacity = await _slots.CountByLotAsync(lot.Id, cancellationToken) - 1;
        slot.Delete(request.AdminId);
        lot.RecordStructureChange(await _floors.CountByLotAsync(lot.Id, cancellationToken), capacity, request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
