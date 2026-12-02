using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;

public class ChangeParkingLotStatusHandler : IRequestHandler<ChangeParkingLotStatusCommand, ParkingLotDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILotStatusChangedNotifier _notifier;

    public ChangeParkingLotStatusHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        ILotStatusChangedNotifier notifier,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    /// <summary>
    /// Changes the operational status of a parking lot and broadcasts the update.
    /// </summary>
    /// <param name="request">Status change command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated parking lot DTO.</returns>
    public async Task<ParkingLotDto> Handle(ChangeParkingLotStatusCommand request, CancellationToken cancellationToken)
    {
        ParkingLotFieldParser.TryParseStatus(request.Status, out var newStatus);

        var lot = await _lotRepository.GetForUpdateAsync(request.LotId, cancellationToken)
            ?? throw ParkingLotErrors.NotFound();

        if (lot.Status == newStatus)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_STATUS_UNCHANGED);
        }

        if (newStatus == ParkingLotStatus.Open &&
            await _slotRepository.CountEffectivePenaltySlotsAsync(lot.Id, cancellationToken: cancellationToken) == 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_LOT_PENALTY_SLOT_REQUIRED_TO_OPEN,
                ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        }

        var oldStatus = lot.Status;
        lot.ChangeStatus(newStatus, request.Reason, request.AdminId);
        _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.LotStatusChange, "ParkingLot", lot.Id.ToString())
        {
            LotId = lot.Id,
            Reason = request.Reason,
            Before = new { status = oldStatus.ToString() },
            After = new { status = newStatus.ToString() }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _notifier.NotifyAsync(new LotStatusChange(
            lot.Id, oldStatus, newStatus, lot.IsActive, lot.IsActive,
            lot.StatusReason, request.AdminId, lot.UpdatedAt!.Value), cancellationToken);

        var counts = await _slotRepository.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        return ParkingLotDto.From(lot, counts.GetValueOrDefault(lot.Id), includeAudit: true);
    }
}
