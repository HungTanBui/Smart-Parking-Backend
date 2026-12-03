using SmartParking.Shared.Contracts.Auditing;
using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.AssignLotManager;

/// <summary>
/// Admin assigns a lot to its manager (lot owner), changes the manager, or removes it (<paramref name="ManagerId"/> null).
/// The manager id is the Identity user id of an account with the Manager role.
/// </summary>
public record AssignLotManagerCommand(Guid LotId, Guid AdminId, Guid? ManagerId) : IRequest<ParkingLotDto>;

public class AssignLotManagerCommandValidator : AbstractValidator<AssignLotManagerCommand>
{
    public AssignLotManagerCommandValidator()
    {
        RuleFor(x => x.ManagerId)
            .Must(id => id != Guid.Empty)
            .WithMessage(ParkingLotMessages.ManagerIdInvalid);
    }
}

public class AssignLotManagerHandler : IRequestHandler<AssignLotManagerCommand, ParkingLotDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;

    public AssignLotManagerHandler(IParkingLotRepository lotRepository, IParkingSlotRepository slotRepository, IUnitOfWork unitOfWork, IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<ParkingLotDto> Handle(AssignLotManagerCommand request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetForUpdateAsync(request.LotId, cancellationToken)
            ?? throw ParkingLotErrors.NotFound();

        var previousManagerId = lot.ManagerId;
        lot.AssignManager(request.ManagerId, request.AdminId);
        _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.LotManagerAssign, "ParkingLot", lot.Id.ToString())
        {
            LotId = lot.Id,
            Before = new { managerId = previousManagerId },
            After = new { managerId = request.ManagerId }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var counts = await _slotRepository.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        return ParkingLotDto.From(lot, counts.GetValueOrDefault(lot.Id), includeAudit: true);
    }
}
