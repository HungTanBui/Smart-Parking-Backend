using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Floors;

/// <summary>
/// Opens a floor or puts the whole floor under maintenance. Slots keep their own status: while the floor is under
/// maintenance its free slots are reported as Maintenance and take no new car or booking, and cars already parked
/// or reserved there can still leave (the result tells the admin how many there are).
/// </summary>
/// <param name="Status">"Open" or "Maintenance".</param>
public record ChangeFloorStatusCommand(
    Guid LotId,
    Guid FloorId,
    Guid AdminId,
    string? Status,
    string? Reason
) : IRequest<FloorStatusChangeResult>;

public class ChangeFloorStatusCommandValidator : AbstractValidator<ChangeFloorStatusCommand>
{
    public const int ReasonMaxLength = 500;

    public ChangeFloorStatusCommandValidator()
    {
        RuleFor(x => x.Status)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(ParkingStructureMessages.FloorStatusRequired)
            .Must(v => StructureRules.TryParseFloorStatus(v, out _)).WithMessage(ParkingStructureMessages.FloorStatusInvalid);

        RuleFor(x => x.Reason)
            .Must(v => v == null || v.Trim().Length <= ReasonMaxLength)
            .WithMessage(ParkingStructureMessages.FloorStatusReasonTooLong);
    }
}

public class ChangeFloorStatusHandler : IRequestHandler<ChangeFloorStatusCommand, FloorStatusChangeResult>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingZoneRepository _zones;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? _notifier;

    public ChangeFloorStatusHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingZoneRepository zones,
        IParkingSlotRepository slots,
        IUnitOfWork unitOfWork,
        SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? notifier = null)
    {
        _lots = lots;
        _floors = floors;
        _zones = zones;
        _slots = slots;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<FloorStatusChangeResult> Handle(ChangeFloorStatusCommand request, CancellationToken cancellationToken)
    {
        StructureRules.TryParseFloorStatus(request.Status, out var newStatus);

        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);
        var floor = await _floors.GetAsync(lot.Id, request.FloorId, cancellationToken)
            ?? throw StructureRules.FloorNotFound();

        if (floor.Status == newStatus)
        {
            throw new BusinessRuleException(ParkingStructureMessages.FloorStatusUnchanged);
        }

        floor.ChangeStatus(newStatus, request.Reason, request.AdminId);
        lot.RecordFloorStatusChange(request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var slots = (await _slots.GetSlotsByFloorAsync(floor.Id, cancellationToken)).ToList();
        var zones = await _zones.GetByFloorAsync(floor.Id, cancellationToken);

        // Only free slots change on the maps (Available <-> Maintenance); parked and reserved ones stay as they are
        var changedSlots = slots
            .Where(s => s.Status == SlotStatus.Available)
            .Select(s => ParkingSlotDto.From(s) with { Status = ParkingSlot.EffectiveStatus(s.Status, newStatus) })
            .ToList();

        var isUnderMaintenance = newStatus == FloorStatus.Maintenance;
        if (_notifier != null)
        {
            var available = isUnderMaintenance ? 0 : changedSlots.Count;
            await _notifier.NotifyFloorStatusChangedAsync(floor.Id, changedSlots, available, slots.Count, cancellationToken);
            await _notifier.NotifyDashboardUpdatedAsync(floor.ParkingLotId, "floor", cancellationToken);
        }

        return new FloorStatusChangeResult(
            FloorDto.From(floor, zones.Count, slots.Count),
            IsUnderMaintenance: isUnderMaintenance,
            OccupiedCount: slots.Count(s => s.Status == SlotStatus.Occupied),
            ReservedCount: slots.Count(s => s.Status == SlotStatus.Reserved),
            ChangedSlots: changedSlots);
    }
}
