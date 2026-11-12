using MediatR;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>
/// The lot owner takes a staff member off duty at their lot. The assignment is ended, not deleted, so the
/// history stays; the person then shows up again among the staff that can be assigned. Their shifts at this lot that
/// have not started yet are removed too (M31), so the schedule does not keep someone who no longer works here.
/// </summary>
public record UnassignLotStaffCommand(Guid LotId, Guid StaffUserId) : IRequest;

public class UnassignLotStaffHandler : IRequestHandler<UnassignLotStaffCommand>
{
    private readonly IStaffAssignmentRepository _assignments;
    private readonly IShiftAssignmentRepository _shifts;
    private readonly IAttendanceRepository _attendance;
    private readonly TimeProvider _timeProvider;
    private readonly ILotStatusChangedNotifier? _notifier;

    /// <summary>Creates the handler.</summary>
    /// <param name="assignments">Staff assignments.</param>
    /// <param name="shifts">Shift assignments (the schedule).</param>
    /// <param name="attendance">Attendance (a shift already clocked into is kept).</param>
    /// <param name="timeProvider">Server clock.</param>
    /// <param name="notifier">Optional real-time notifier.</param>
    public UnassignLotStaffHandler(
        IStaffAssignmentRepository assignments,
        IShiftAssignmentRepository shifts,
        IAttendanceRepository attendance,
        TimeProvider timeProvider,
        ILotStatusChangedNotifier? notifier = null)
    {
        _assignments = assignments;
        _shifts = shifts;
        _attendance = attendance;
        _timeProvider = timeProvider;
        _notifier = notifier;
    }

    /// <summary>
    /// Ends the active assignment at this lot (keeps its shift note) and removes the person's unstarted shifts at this
    /// lot; 404 when the person is not on duty here.
    /// </summary>
    public async Task Handle(UnassignLotStaffCommand request, CancellationToken cancellationToken)
    {
        var assignment = await LotStaffLookup.FindActiveAsync(_assignments, request.LotId, request.StaffUserId, cancellationToken);

        var now = _timeProvider.GetUtcNow();
        var upcoming = (await _shifts.GetByStaffAndTimeRangeAsync(request.StaffUserId, now, DateTimeOffset.MaxValue, cancellationToken))
            .Where(s => s.ParkingLotId == request.LotId && s.StartsAt > now)
            .ToList();
        if (upcoming.Count > 0)
        {
            // Clock-in opens a little before the start, so a shift already clocked into stays with its attendance
            var clockedIn = (await _attendance.GetByAssignmentIdsAsync(upcoming.Select(s => s.Id).ToList(), cancellationToken))
                .Where(a => a.ClockInAt != null)
                .Select(a => a.ShiftAssignmentId)
                .ToHashSet();
            foreach (var shift in upcoming.Where(s => !clockedIn.Contains(s.Id)))
            {
                _shifts.Remove(shift);
            }
        }

        assignment.Deactivate();
        // UpdateAsync saves the whole unit of work, so the removed shifts and the ended assignment commit together
        await _assignments.UpdateAsync(assignment, cancellationToken);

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
