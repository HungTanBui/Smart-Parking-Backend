using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Commands.ResetLotPolicyToDefault;

/// <summary>
/// Drops the lot's own policy: its published version is superseded (kept as evidence, never deleted) and the lot
/// uses the SPACEIN default again. A lot already on the default is left unchanged. The draft, if any, is kept.
/// </summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
public record ResetLotPolicyToDefaultCommand(LotCaller Caller, Guid LotId) : IRequest<ManagerLotPolicyDto>;

/// <summary>Handles <see cref="ResetLotPolicyToDefaultCommand"/>.</summary>
public class ResetLotPolicyToDefaultHandler : IRequestHandler<ResetLotPolicyToDefaultCommand, ManagerLotPolicyDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;
    private readonly LotAccess _lotAccess;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotAccess">Per-lot access rules.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="clock">Clock.</param>
    public ResetLotPolicyToDefaultHandler(
        IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess, IUnitOfWork unitOfWork, TimeProvider clock,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    /// <summary>
    /// Supersedes the lot's published version when there is one.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The manager view after the reset.</returns>
    /// <exception cref="ConflictException">The published version changed after it was read.</exception>
    public async Task<ManagerLotPolicyDto> Handle(ResetLotPolicyToDefaultCommand request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);

        var current = await _policies.GetByStatusAsync(request.LotId, ParkingPolicyStatus.Published, cancellationToken);
        if (current != null)
        {
            current.Supersede(_clock.GetUtcNow().UtcDateTime);
            _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.PolicyDelete, "ParkingPolicy", current.Id.ToString())
            {
                LotId = request.LotId
            });
            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is UniqueConstraintViolationException or ConcurrencyException)
            {
                throw new ConflictException(ParkingPolicyMessages.ConcurrentUpdate);
            }
        }

        return await ParkingPolicyRules.BuildManagerViewAsync(_policies, request.LotId, cancellationToken);
    }
}
