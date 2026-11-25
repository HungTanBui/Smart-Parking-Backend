using MediatR;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>Whether a staff member may act at a lot right now according to the shift roster (row 18).</summary>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="ParkingLotId">The lot.</param>
public sealed record IsStaffOnShiftQuery(Guid StaffUserId, Guid ParkingLotId) : IRequest<bool>;

/// <summary>Handles <see cref="IsStaffOnShiftQuery"/>.</summary>
public sealed class IsStaffOnShiftHandler(IShiftAssignmentRepository shifts, TimeProvider? time = null)
    : IRequestHandler<IsStaffOnShiftQuery, bool>
{
    /// <summary>Staff may start a little before and hand over a little after their scheduled shift.</summary>
    public static readonly TimeSpan ShiftGrace = TimeSpan.FromMinutes(30);

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>
    /// A lot that has shifts scheduled for today requires a shift covering now (with grace). A lot with nothing
    /// scheduled today keeps the old rule (assignment only), so a lot that forgot today's roster is not locked out.
    /// </summary>
    public async Task<bool> Handle(IsStaffOnShiftQuery request, CancellationToken cancellationToken)
    {
        var nowLocal = _time.GetUtcNow().ToOffset(TimeSpan.FromHours(7));
        var today = DateOnly.FromDateTime(nowLocal.DateTime);
        var todaysRoster = await shifts.GetByLotAndDateRangeAsync(request.ParkingLotId, today.AddDays(-1), today, cancellationToken);
        if (todaysRoster.Count == 0)
        {
            return true;
        }

        var now = _time.GetUtcNow();
        var mine = await shifts.GetByStaffAndTimeRangeAsync(request.StaffUserId, now - ShiftGrace, now + ShiftGrace, cancellationToken);
        return mine.Any(a => a.ParkingLotId == request.ParkingLotId && a.StartsAt - ShiftGrace <= now && now <= a.EndsAt + ShiftGrace);
    }
}
