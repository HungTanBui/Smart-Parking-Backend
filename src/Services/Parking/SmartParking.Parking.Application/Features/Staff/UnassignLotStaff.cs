using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>
/// The lot owner takes a staff member off duty at their lot. The assignment is ended, not deleted, so the
/// history stays; the person then shows up again among the staff that can be assigned. Their shifts at this lot that
/// have not started yet are removed too (M31) by the Workforce service, so the schedule does not keep someone who no
/// longer works here.
/// </summary>
public record UnassignLotStaffCommand(Guid LotId, Guid StaffUserId) : IRequest;

public class UnassignLotStaffHandler : IRequestHandler<UnassignLotStaffCommand>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IStaffAssignmentRepository _assignments;
    private readonly IWorkforceGateway _workforce;
    private readonly ILogger<UnassignLotStaffHandler> _logger;
    private readonly ILotStatusChangedNotifier? _notifier;

    /// <summary>Creates the handler.</summary>
    /// <param name="assignments">Staff assignments.</param>
    /// <param name="workforce">Workforce service (removes the person's unstarted shifts).</param>
    /// <param name="logger">Logger; optional.</param>
    /// <param name="notifier">Optional real-time notifier.</param>
    public UnassignLotStaffHandler(
        IStaffAssignmentRepository assignments,
        IWorkforceGateway workforce,
        ILogger<UnassignLotStaffHandler>? logger = null,
        ILotStatusChangedNotifier? notifier = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _assignments = assignments;
        _workforce = workforce;
        _logger = logger ?? NullLogger<UnassignLotStaffHandler>.Instance;
        _notifier = notifier;
    }

    /// <summary>
    /// Ends the active assignment at this lot (keeps its shift note) and removes the person's unstarted shifts at this
    /// lot; 404 when the person is not on duty here.
    /// </summary>
    /// <param name="request">The lot and the staff member.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the person is off the lot.</returns>
    public async Task Handle(UnassignLotStaffCommand request, CancellationToken cancellationToken)
    {
        var assignment = await LotStaffLookup.FindActiveAsync(_assignments, request.LotId, request.StaffUserId, cancellationToken);

        assignment.Deactivate();
        _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.StaffRevoke, "StaffAssignment", assignment.Id.ToString())
        {
            LotId = request.LotId,
            Before = new { staffUserId = request.StaffUserId, active = true },
            After = new { active = false }
        });
        await _assignments.UpdateAsync(assignment, cancellationToken);

        try
        {
            await _workforce.ReleaseStaffFromLotAsync(request.StaffUserId, request.LotId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The person is already off the lot, so clock-in/out there is refused (Workforce checks the duty); only
            // their leftover future shifts stay on the schedule until removed by hand.
            _logger.LogWarning(ex, "Workforce did not remove the future shifts of staff {StaffUserId} at lot {LotId}.",
                request.StaffUserId, request.LotId);
        }

        if (_notifier != null)
        {
            await _notifier.NotifyStaffAssignmentChangedAsync(
                new StaffAssignmentChangedNotice(
                    request.StaffUserId,
                    Guid.Empty,
                    string.Empty,
                    string.Empty,
                    null,
                    DateTimeOffset.UtcNow),
                broadcastToAll: false,
                cancellationToken);
        }
    }
}
