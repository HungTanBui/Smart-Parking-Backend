using MediatR;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// A staff member was taken off a lot (Parking): their shifts at that lot that have not started yet are removed, so the
/// schedule does not keep someone who no longer works there.
/// </summary>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="LotId">The lot they were taken off.</param>
public sealed record ReleaseStaffFromLotCommand(Guid StaffUserId, Guid LotId) : IRequest<int>;

/// <summary>Handles <see cref="ReleaseStaffFromLotCommand"/>.</summary>
public sealed class ReleaseStaffFromLotHandler : IRequestHandler<ReleaseStaffFromLotCommand, int>
{
    private readonly IShiftAssignmentRepository _shifts;
    private readonly IAttendanceRepository _attendance;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="shifts">Shift assignments (the schedule).</param>
    /// <param name="attendance">Attendance (a shift already clocked into is kept).</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="timeProvider">Server clock.</param>
    public ReleaseStaffFromLotHandler(
        IShiftAssignmentRepository shifts,
        IAttendanceRepository attendance,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _shifts = shifts;
        _attendance = attendance;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Removes the person's unstarted shifts at the lot. Clock-in opens a little before the start, so a shift already
    /// clocked into stays with its attendance.
    /// </summary>
    /// <param name="request">The staff member and the lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of shifts removed.</returns>
    public async Task<int> Handle(ReleaseStaffFromLotCommand request, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var upcoming = (await _shifts.GetByStaffAndTimeRangeAsync(request.StaffUserId, now, DateTimeOffset.MaxValue, cancellationToken))
            .Where(s => s.ParkingLotId == request.LotId && s.StartsAt > now)
            .ToList();
        if (upcoming.Count == 0)
        {
            return 0;
        }

        var clockedIn = (await _attendance.GetByAssignmentIdsAsync(upcoming.Select(s => s.Id).ToList(), cancellationToken))
            .Where(a => a.ClockInAt != null)
            .Select(a => a.ShiftAssignmentId)
            .ToHashSet();
        var removed = 0;
        foreach (var shift in upcoming.Where(s => !clockedIn.Contains(s.Id)))
        {
            _shifts.Remove(shift);
            removed++;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return removed;
    }
}
