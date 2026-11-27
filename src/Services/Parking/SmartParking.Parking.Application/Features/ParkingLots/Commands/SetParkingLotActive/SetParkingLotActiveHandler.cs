using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.SetParkingLotActive;

public class SetParkingLotActiveHandler : IRequestHandler<SetParkingLotActiveCommand, ParkingLotDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILotStatusChangedNotifier _notifier;

    public SetParkingLotActiveHandler(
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
    /// Activates or deactivates a parking lot and records an audit entry.
    /// </summary>
    /// <param name="request">Activation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated parking lot DTO.</returns>
    public async Task<ParkingLotDto> Handle(SetParkingLotActiveCommand request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetForUpdateAsync(request.LotId, cancellationToken)
            ?? throw ParkingLotErrors.NotFound();

        if (lot.IsActive == request.Active)
        {
            throw new BusinessRuleException(request.Active ? ErrorCodes.MSG_ALREADY_ACTIVE : ErrorCodes.MSG_ALREADY_INACTIVE);
        }

        if (request.Active)
        {
            // While it was inactive another active lot may have taken the same name and address
            if (await _lotRepository.ActiveNameAddressExistsAsync(lot.Name, lot.Address, lot.Id, cancellationToken))
            {
                throw new ConflictException(ErrorCodes.MSG_NAME_ADDRESS_EXISTS);
            }

            lot.Activate(request.AdminId);
        }
        else
        {
            lot.Deactivate(request.AdminId);
        }

        _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.LotStatusChange, "ParkingLot", lot.Id.ToString())
        {
            LotId = lot.Id,
            Before = new { active = !request.Active },
            After = new { active = request.Active }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _notifier.NotifyAsync(new LotStatusChange(
            lot.Id, lot.Status, lot.Status, !request.Active, request.Active,
            null, request.AdminId, lot.UpdatedAt!.Value), cancellationToken);

        var counts = await _slotRepository.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        return ParkingLotDto.From(lot, counts.GetValueOrDefault(lot.Id), includeAudit: true);
    }
}
