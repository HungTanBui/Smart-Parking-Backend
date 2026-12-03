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

public record GetZoneSlotsQuery(Guid LotId, Guid ZoneId, bool CallerIsAdmin) : IRequest<IReadOnlyList<ZoneSlotDto>>;

public record GetSlotByIdQuery(Guid LotId, Guid SlotId, bool CallerIsAdmin) : IRequest<ManagedSlotDto>;

public class SlotQueriesHandler :
    IRequestHandler<GetZoneSlotsQuery, IReadOnlyList<ZoneSlotDto>>,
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

    public async Task<IReadOnlyList<ZoneSlotDto>> Handle(GetZoneSlotsQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var zone = await _zones.GetAsync(request.LotId, request.ZoneId, cancellationToken) ?? throw StructureRules.ZoneNotFound();

        var slots = await _slots.GetByZoneAsync(zone.Id, cancellationToken);
        return slots.Select(ZoneSlotDto.From).ToList();
    }

    public async Task<ManagedSlotDto> Handle(GetSlotByIdQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var slot = await _slots.GetInLotAsync(request.LotId, request.SlotId, cancellationToken) ?? throw StructureRules.SlotNotFound();
        var dto = ManagedSlotDto.From(slot, slot.Zone.ZoneCode);
        // The public route is anonymous: the plate of the parked car is only returned to admins here; managers read it through their own route (H3)
        return request.CallerIsAdmin ? dto : dto with { CurrentPlateNumber = null };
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

/// <summary>Updates type, "near elevator" and (optionally) the 2D/3D layout of one slot. Status is changed by the slots API.</summary>
public record UpdateSlotCommand(
    Guid LotId,
    Guid SlotId,
    Guid AdminId,
    string? SlotType,
    bool IsNearElevator,
    float? PositionX,
    float? PositionY,
    float? PositionZ,
    float? RotationY,
    int? Row = null,
    int? Col = null,
    string? Orientation = null,
    float? Width = null,
    float? Height = null,
    bool? IsPenaltySlot = null
) : IRequest<ManagedSlotDto>;

public class UpdateSlotCommandValidator : AbstractValidator<UpdateSlotCommand>
{
    public UpdateSlotCommandValidator()
    {
        RuleFor(x => x.SlotType)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(ParkingStructureMessages.SlotTypeRequired)
            .Must(v => StructureRules.TryParseSlotType(v, out _)).WithMessage(ParkingStructureMessages.SlotTypeInvalid);

        RuleFor(x => x.Orientation)
            .Must(StructureRules.IsValidOrientation)
            .When(x => x.Orientation != null)
            .WithMessage(ParkingStructureMessages.OrientationInvalid);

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

    /// <summary>
    /// Updates a slot's type, elevator proximity, 2D/3D layout, and optional penalty flag,
    /// blocking un-flagging the last effective penalty slot of an Open lot.
    /// </summary>
    /// <param name="request">The slot update command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="ManagedSlotDto"/>.</returns>
    public async Task<ManagedSlotDto> Handle(UpdateSlotCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var slot = await _slots.GetInLotAsync(lot.Id, request.SlotId, cancellationToken) ?? throw StructureRules.SlotNotFound();
        StructureRules.TryParseSlotType(request.SlotType, out var slotType);

        // Un-flagging an individual penalty slot only removes its penalty status when its parent zone is not a penalty zone.
        if (lot.Status == ParkingLotStatus.Open &&
            request.IsPenaltySlot == false &&
            slot.IsPenaltySlot &&
            !(slot.Zone?.IsPenaltyZone ?? false) &&
            await _slots.CountEffectivePenaltySlotsAsync(lot.Id, excludeSlotId: slot.Id, cancellationToken: cancellationToken) == 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_CANNOT_REMOVE_LAST_PENALTY_SLOT,
                ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        }

        slot.UpdateLayout(
            slotType,
            request.IsNearElevator,
            request.PositionX,
            request.PositionY,
            request.PositionZ,
            request.RotationY,
            request.Row,
            request.Col,
            request.Orientation,
            request.Width,
            request.Height,
            request.IsPenaltySlot);

        lot.RecordStructureChange(
            await _floors.CountByLotAsync(lot.Id, cancellationToken),
            await _slots.CountByLotAsync(lot.Id, cancellationToken),
            request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ManagedSlotDto.From(slot, slot.Zone.ZoneCode);
    }
}

// ── Batch Update Slots (OR-LOT-04, OR-LOT-05) ────────────────────────────

public record BatchUpdateSlotsCommand(
    Guid LotId,
    Guid AdminId,
    IReadOnlyList<Guid>? SlotIds,
    string? SlotType,
    string? Status,
    bool ApplySafetySwitch = true
) : IRequest<BatchUpdateSlotsResultDto>;

public class BatchUpdateSlotsCommandValidator : AbstractValidator<BatchUpdateSlotsCommand>
{
    public BatchUpdateSlotsCommandValidator()
    {
        RuleFor(x => x.SlotIds)
            .Must(ids => ids is { Count: > 0 })
            .WithMessage(ParkingStructureMessages.SlotIdsRequired);

        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.SlotType) || !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage(ParkingStructureMessages.BatchChangeRequired)
            .OverridePropertyName("slotType");

        RuleFor(x => x.SlotType)
            .Must(v => StructureRules.TryParseSlotType(v, out _))
            .When(x => !string.IsNullOrWhiteSpace(x.SlotType))
            .WithMessage(ParkingStructureMessages.SlotTypeInvalid);

        RuleFor(x => x.Status)
            .Must(v => StructureRules.TryParseSlotStatus(v, out _))
            .When(x => !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage(ParkingStructureMessages.SlotStatusInvalid);
    }
}

public class BatchUpdateSlotsHandler : IRequestHandler<BatchUpdateSlotsCommand, BatchUpdateSlotsResultDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? _notifier;

    public BatchUpdateSlotsHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingSlotRepository slots,
        IUnitOfWork unitOfWork,
        SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? notifier = null)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<BatchUpdateSlotsResultDto> Handle(BatchUpdateSlotsCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var distinctIds = request.SlotIds!.Distinct().ToList();
        var slots = await _slots.GetByIdsInLotAsync(lot.Id, distinctIds, cancellationToken);

        if (slots.Count != distinctIds.Count)
        {
            throw StructureRules.SlotNotFound();
        }

        SlotType? targetType = null;
        if (!string.IsNullOrWhiteSpace(request.SlotType) && StructureRules.TryParseSlotType(request.SlotType, out var parsedType))
        {
            targetType = parsedType;
        }

        SlotStatus? targetStatus = null;
        if (!string.IsNullOrWhiteSpace(request.Status) && StructureRules.TryParseSlotStatus(request.Status, out var parsedStatus))
        {
            targetStatus = parsedStatus;
        }

        var safetySwitchArmedCount = 0;
        foreach (var slot in slots)
        {
            if (targetType.HasValue)
            {
                slot.UpdateSlotType(targetType.Value);
            }

            if (targetStatus.HasValue)
            {
                slot.ApplyAdminStatus(
                    targetStatus.Value,
                    request.ApplySafetySwitch,
                    out var previousStatus,
                    out var safetySwitchArmed);

                if (safetySwitchArmed)
                {
                    safetySwitchArmedCount++;
                }
                else if (previousStatus.HasValue)
                {
                    var batchHistory = SlotStatusHistory.Create(
                        slot.Id,
                        previousStatus.Value,
                        slot.Status,
                        "Batch status update",
                        request.AdminId.ToString(),
                        slot.CurrentPlateNumber);
                    slot.StatusHistories.Add(batchHistory);
                    await _slots.AddStatusHistoryAsync(batchHistory, cancellationToken);
                }
            }
        }

        lot.RecordStructureChange(
            await _floors.CountByLotAsync(lot.Id, cancellationToken),
            await _slots.CountByLotAsync(lot.Id, cancellationToken),
            request.AdminId);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var rawSlots = slots.Select(ParkingSlotDto.From).ToList();
        if (_notifier != null)
        {
            foreach (var floorGroup in rawSlots.GroupBy(s => s.FloorId))
            {
                await _notifier.NotifySlotsBatchUpdatedAsync(lot.Id, floorGroup.Key, floorGroup.ToList(), cancellationToken);
            }
        }

        return new BatchUpdateSlotsResultDto(
            UpdatedCount: slots.Count,
            SafetySwitchArmedCount: safetySwitchArmedCount,
            Slots: slots.Select(s => ManagedSlotDto.From(s, s.Zone?.ZoneCode ?? string.Empty)).ToList(),
            RawSlots: rawSlots);
    }
}

// ── Save Floor Layout (2D & 3D Architectural Grid Sync) ──────────────────

public record FloorSlotLayoutItemInput(
    Guid Id,
    string? SlotType,
    bool? IsNearElevator,
    int? Row,
    int? Col,
    string? Orientation,
    float? Width,
    float? Height,
    float? PositionX,
    float? PositionY,
    float? PositionZ,
    float? RotationY);

public record SaveFloorLayoutCommand(
    Guid LotId,
    Guid FloorId,
    Guid AdminId,
    IReadOnlyList<FloorSlotLayoutItemInput>? Slots
) : IRequest<SaveFloorLayoutResultDto>;

public class SaveFloorLayoutCommandValidator : AbstractValidator<SaveFloorLayoutCommand>
{
    public SaveFloorLayoutCommandValidator()
    {
        RuleFor(x => x.Slots)
            .NotNull()
            .WithMessage(ParkingStructureMessages.SlotIdsRequired);

        RuleForEach(x => x.Slots).ChildRules(item =>
        {
            item.RuleFor(x => x.SlotType)
                .Must(v => StructureRules.TryParseSlotType(v, out _))
                .When(x => !string.IsNullOrWhiteSpace(x.SlotType))
                .WithMessage(ParkingStructureMessages.SlotTypeInvalid);

            item.RuleFor(x => x.Orientation)
                .Must(StructureRules.IsValidOrientation)
                .When(x => x.Orientation != null)
                .WithMessage(ParkingStructureMessages.OrientationInvalid);

            item.RuleFor(x => x.PositionX).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
            item.RuleFor(x => x.PositionY).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
            item.RuleFor(x => x.PositionZ).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
            item.RuleFor(x => x.RotationY).Must(StructureRules.IsValidCoordinate).WithMessage(ParkingStructureMessages.CoordinateInvalid);
        });
    }
}

public class SaveFloorLayoutHandler : IRequestHandler<SaveFloorLayoutCommand, SaveFloorLayoutResultDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? _notifier;

    public SaveFloorLayoutHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingSlotRepository slots,
        IUnitOfWork unitOfWork,
        SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? notifier = null)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<SaveFloorLayoutResultDto> Handle(SaveFloorLayoutCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var floor = await _floors.GetAsync(lot.Id, request.FloorId, cancellationToken) ?? throw StructureRules.FloorNotFound();

        var existingSlots = await _slots.GetTrackedByFloorInLotAsync(lot.Id, floor.Id, cancellationToken);
        var slotMap = existingSlots.ToDictionary(s => s.Id);

        var syncedCount = 0;
        foreach (var item in request.Slots ?? Array.Empty<FloorSlotLayoutItemInput>())
        {
            if (!slotMap.TryGetValue(item.Id, out var slot))
            {
                continue;
            }

            var slotType = !string.IsNullOrWhiteSpace(item.SlotType) && StructureRules.TryParseSlotType(item.SlotType, out var parsedType)
                ? parsedType
                : slot.SlotType;

            slot.UpdateLayout(
                slotType,
                item.IsNearElevator ?? slot.IsNearElevator,
                item.PositionX,
                item.PositionY,
                item.PositionZ,
                item.RotationY,
                item.Row,
                item.Col,
                item.Orientation,
                item.Width,
                item.Height);

            syncedCount++;
        }

        lot.RecordStructureChange(
            await _floors.CountByLotAsync(lot.Id, cancellationToken),
            await _slots.CountByLotAsync(lot.Id, cancellationToken),
            request.AdminId);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (_notifier != null)
        {
            await _notifier.NotifyFloorLayoutUpdatedAsync(lot.Id, floor.Id, cancellationToken);
        }

        return new SaveFloorLayoutResultDto(floor.Id, syncedCount);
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

    /// <summary>
    /// Soft-deletes a parking slot while preventing deletion of in-use slots or the last effective penalty slot of an Open lot.
    /// </summary>
    /// <param name="request">The slot deletion command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see cref="Unit.Value"/> upon completion.</returns>
    public async Task<Unit> Handle(DeleteSlotCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var slot = await _slots.GetInLotAsync(lot.Id, request.SlotId, cancellationToken) ?? throw StructureRules.SlotNotFound();

        if (slot.IsInUse)
        {
            throw new ConflictException(ParkingStructureMessages.SlotInUse);
        }

        if (lot.Status == ParkingLotStatus.Open &&
            slot.IsEffectivePenaltySlot &&
            await _slots.CountEffectivePenaltySlotsAsync(lot.Id, excludeSlotId: slot.Id, cancellationToken: cancellationToken) == 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_CANNOT_REMOVE_LAST_PENALTY_SLOT,
                ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        }

        var capacity = await _slots.CountByLotAsync(lot.Id, cancellationToken) - 1;
        slot.Delete(request.AdminId);
        lot.RecordStructureChange(await _floors.CountByLotAsync(lot.Id, cancellationToken), capacity, request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
