using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Zones;

// ── Queries (public; a deactivated lot is only visible to admins) ────────

public record GetZonesQuery(Guid LotId, Guid FloorId, bool CallerIsAdmin) : IRequest<IReadOnlyList<ZoneDto>>;

public record GetZoneByIdQuery(Guid LotId, Guid ZoneId, bool CallerIsAdmin) : IRequest<ZoneDto>;

public class ZoneQueriesHandler :
    IRequestHandler<GetZonesQuery, IReadOnlyList<ZoneDto>>,
    IRequestHandler<GetZoneByIdQuery, ZoneDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;

    public ZoneQueriesHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingZoneRepository zones, IParkingSlotRepository slots)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
    }

    public async Task<IReadOnlyList<ZoneDto>> Handle(GetZonesQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        _ = await _floors.GetAsync(request.LotId, request.FloorId, cancellationToken) ?? throw StructureRules.FloorNotFound();

        var zones = await _zones.GetByFloorAsync(request.FloorId, cancellationToken);
        var counts = await _slots.CountByZoneOfLotAsync(request.LotId, cancellationToken);
        return zones.Select(z => ZoneDto.From(z, counts.GetValueOrDefault(z.Id))).ToList();
    }

    public async Task<ZoneDto> Handle(GetZoneByIdQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);
        var zone = await _zones.GetAsync(request.LotId, request.ZoneId, cancellationToken) ?? throw StructureRules.ZoneNotFound();
        return ZoneDto.From(zone, await _slots.CountByZoneAsync(zone.Id, cancellationToken));
    }
}

// ── Create ───────────────────────────────────────────────────────────────

/// <param name="ZoneCode">1–5 upper-case letters/digits, unique among the lot's active zones; part of the slot codes, cannot change.</param>
public record CreateZoneCommand(Guid LotId, Guid FloorId, Guid AdminId, string? ZoneCode, string? ZoneName, string? Description, bool IsPenaltyZone = false) : IRequest<ZoneDto>;

public class CreateZoneCommandValidator : AbstractValidator<CreateZoneCommand>
{
    public CreateZoneCommandValidator()
    {
        RuleFor(x => x.ZoneCode)
            .Must(StructureRules.IsValidCodePart).WithMessage(ParkingStructureMessages.ZoneCodeInvalid);

        ZoneFieldRules.Apply(this, x => x.ZoneName, x => x.Description);
    }
}

public class CreateZoneHandler : IRequestHandler<CreateZoneCommand, ZoneDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public CreateZoneHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingZoneRepository zones, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<ZoneDto> Handle(CreateZoneCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var floor = await _floors.GetAsync(lot.Id, request.FloorId, cancellationToken) ?? throw StructureRules.FloorNotFound();
        var code = request.ZoneCode!.Trim().ToUpperInvariant();

        if (await _zones.ZoneCodeExistsAsync(lot.Id, code, cancellationToken))
        {
            throw new ConflictException(ParkingStructureMessages.ZoneCodeExists);
        }

        var zone = ParkingZone.Create(lot.Id, floor.Id, code, request.ZoneName!, string.IsNullOrWhiteSpace(request.Description) ? null : request.Description, request.IsPenaltyZone);
        await _zones.AddAsync(zone, cancellationToken);

        lot.RecordStructureChange(
            await _floors.CountByLotAsync(lot.Id, cancellationToken),
            await _slots.CountByLotAsync(lot.Id, cancellationToken),
            request.AdminId);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(ParkingStructureMessages.ZoneCodeExists);
        }

        return ZoneDto.From(zone, 0);
    }
}

// ── Update ───────────────────────────────────────────────────────────────

/// <summary>Updates name and description. The code and the floor of a zone never change.</summary>
public record UpdateZoneCommand(Guid LotId, Guid ZoneId, Guid AdminId, string? ZoneName, string? Description, bool? IsPenaltyZone = null) : IRequest<ZoneDto>;

public class UpdateZoneCommandValidator : AbstractValidator<UpdateZoneCommand>
{
    public UpdateZoneCommandValidator()
    {
        ZoneFieldRules.Apply(this, x => x.ZoneName, x => x.Description);
    }
}

public class UpdateZoneHandler : IRequestHandler<UpdateZoneCommand, ZoneDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateZoneHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingZoneRepository zones, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Updates zone metadata and penalty flag, blocking un-flagging the last penalty zone of an Open lot
    /// when no other effective penalty slots remain.
    /// </summary>
    /// <param name="request">The zone update command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="ZoneDto"/>.</returns>
    public async Task<ZoneDto> Handle(UpdateZoneCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var zone = await _zones.GetAsync(lot.Id, request.ZoneId, cancellationToken) ?? throw StructureRules.ZoneNotFound();

        if (lot.Status == ParkingLotStatus.Open &&
            zone.IsPenaltyZone &&
            request.IsPenaltyZone == false &&
            await _slots.CountEffectivePenaltySlotsAsync(lot.Id, unflaggedZoneId: zone.Id, cancellationToken: cancellationToken) == 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_CANNOT_REMOVE_LAST_PENALTY_SLOT,
                ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        }

        zone.Update(request.ZoneName!, request.Description, request.IsPenaltyZone);
        var slotCount = await _slots.CountByLotAsync(lot.Id, cancellationToken);
        lot.RecordStructureChange(await _floors.CountByLotAsync(lot.Id, cancellationToken), slotCount, request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ZoneDto.From(zone, await _slots.CountByZoneAsync(zone.Id, cancellationToken));
    }
}

// ── Delete ───────────────────────────────────────────────────────────────

/// <summary>Soft-deletes a zone; only allowed when it has no active slot left (409 otherwise).</summary>
public record DeleteZoneCommand(Guid LotId, Guid ZoneId, Guid AdminId) : IRequest<Unit>;

public class DeleteZoneHandler : IRequestHandler<DeleteZoneCommand, Unit>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteZoneHandler(IParkingLotRepository lots, IParkingFloorRepository floors, IParkingZoneRepository zones, IParkingSlotRepository slots, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(DeleteZoneCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var zone = await _zones.GetAsync(lot.Id, request.ZoneId, cancellationToken) ?? throw StructureRules.ZoneNotFound();

        if (await _slots.CountByZoneAsync(zone.Id, cancellationToken) > 0)
        {
            throw new ConflictException(ParkingStructureMessages.ZoneHasActiveSlots);
        }

        zone.Deactivate();
        lot.RecordStructureChange(
            await _floors.CountByLotAsync(lot.Id, cancellationToken),
            await _slots.CountByLotAsync(lot.Id, cancellationToken),
            request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}

internal static class ZoneFieldRules
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 255;

    public static void Apply<T>(
        AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string?>> name,
        System.Linq.Expressions.Expression<Func<T, string?>> description)
    {
        validator.RuleFor(name)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(ParkingStructureMessages.ZoneNameRequired)
            .Must(v => v!.Trim().Length <= NameMaxLength).WithMessage(ParkingStructureMessages.ZoneNameTooLong);

        validator.RuleFor(description)
            .Must(v => v == null || v.Trim().Length <= DescriptionMaxLength)
            .WithMessage(ParkingStructureMessages.ZoneDescriptionTooLong);
    }
}
