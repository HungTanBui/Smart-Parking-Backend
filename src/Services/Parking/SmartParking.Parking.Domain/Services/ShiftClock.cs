using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Services;

public sealed record AttendanceState(
    AttendancePhase Phase,
    bool IsLate,
    bool IsEarlyLeave,
    int LateMinutes,
    int EarlyLeaveMinutes);

public static class ShiftClock
{
    public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    public const int ClockInEarlyMinutes = 15;
    public const int GraceMinutes = 5;
    public const int MissingClockOutAfterHours = 2;
    public const int GeofenceMeters = 300;

    /// <summary>
    /// Converts a Vietnam work date and local shift times to a UTC work window.
    /// </summary>
    /// <param name="workDate">The Vietnam date on which the shift starts.</param>
    /// <param name="start">The local shift start time.</param>
    /// <param name="end">The local shift end time.</param>
    /// <returns>The UTC start and end timestamps.</returns>
    public static (DateTimeOffset StartsAt, DateTimeOffset EndsAt) ToWorkWindow(
        DateOnly workDate,
        TimeOnly start,
        TimeOnly end)
    {
        var startsAt = new DateTimeOffset(workDate.ToDateTime(start), VietnamOffset);
        var endDate = end <= start ? workDate.AddDays(1) : workDate;
        var endsAt = new DateTimeOffset(endDate.ToDateTime(end), VietnamOffset);
        return (startsAt.ToUniversalTime(), endsAt.ToUniversalTime());
    }

    /// <summary>
    /// Determines whether two half-open work windows overlap.
    /// </summary>
    /// <param name="aStartsAt">The first window start.</param>
    /// <param name="aEndsAt">The first window end.</param>
    /// <param name="bStartsAt">The second window start.</param>
    /// <param name="bEndsAt">The second window end.</param>
    /// <returns>True when the windows overlap; otherwise false.</returns>
    public static bool Overlaps(
        DateTimeOffset aStartsAt,
        DateTimeOffset aEndsAt,
        DateTimeOffset bStartsAt,
        DateTimeOffset bEndsAt) => aStartsAt < bEndsAt && bStartsAt < aEndsAt;

    /// <summary>
    /// Calculates whole minutes falling within the Vietnam 22:00-06:00 night period.
    /// </summary>
    /// <param name="from">The inclusive range start.</param>
    /// <param name="to">The exclusive range end.</param>
    /// <returns>The number of whole night minutes.</returns>
    public static int NightMinutes(DateTimeOffset from, DateTimeOffset to)
    {
        if (to <= from)
        {
            return 0;
        }

        var localFrom = from.ToOffset(VietnamOffset);
        var localTo = to.ToOffset(VietnamOffset);
        var firstDate = DateOnly.FromDateTime(localFrom.DateTime).AddDays(-1);
        var lastDate = DateOnly.FromDateTime(localTo.DateTime);
        var total = TimeSpan.Zero;

        for (var date = firstDate; date <= lastDate; date = date.AddDays(1))
        {
            var nightStart = new DateTimeOffset(date.ToDateTime(new TimeOnly(22, 0)), VietnamOffset);
            var nightEnd = new DateTimeOffset(date.AddDays(1).ToDateTime(new TimeOnly(6, 0)), VietnamOffset);
            var overlapStart = localFrom > nightStart ? localFrom : nightStart;
            var overlapEnd = localTo < nightEnd ? localTo : nightEnd;
            if (overlapEnd > overlapStart)
            {
                total += overlapEnd - overlapStart;
            }
        }

        return (int)total.TotalMinutes;
    }

    /// <summary>
    /// Calculates paid whole minutes between clock-in and clock-out.
    /// </summary>
    /// <param name="clockIn">The clock-in timestamp.</param>
    /// <param name="clockOut">The clock-out timestamp.</param>
    /// <param name="breakMinutes">The unpaid break duration.</param>
    /// <returns>Non-negative paid whole minutes.</returns>
    public static int WorkedMinutes(DateTimeOffset clockIn, DateTimeOffset clockOut, int breakMinutes)
    {
        var minutes = (int)(clockOut - clockIn).TotalMinutes - breakMinutes;
        return Math.Max(0, minutes);
    }

    /// <summary>
    /// Evaluates the current attendance phase and punctuality flags for an assignment.
    /// </summary>
    /// <param name="assignment">The assignment snapshot.</param>
    /// <param name="attendance">The optional attendance record.</param>
    /// <param name="now">The current server timestamp.</param>
    /// <returns>The evaluated attendance state.</returns>
    public static AttendanceState Evaluate(ShiftAssignment assignment, Attendance? attendance, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(assignment);

        var clockIn = attendance?.ClockInAt;
        var clockOut = attendance?.ClockOutAt;
        var isLate = clockIn > assignment.StartsAt.AddMinutes(GraceMinutes);
        var isEarlyLeave = clockOut < assignment.EndsAt.AddMinutes(-GraceMinutes);
        var lateMinutes = isLate ? Math.Max(0, (int)(clockIn!.Value - assignment.StartsAt).TotalMinutes) : 0;
        var earlyLeaveMinutes = isEarlyLeave ? Math.Max(0, (int)(assignment.EndsAt - clockOut!.Value).TotalMinutes) : 0;

        AttendancePhase phase;
        if (clockOut.HasValue)
        {
            phase = AttendancePhase.Finished;
        }
        else if (clockIn.HasValue)
        {
            phase = now >= assignment.EndsAt.AddHours(MissingClockOutAfterHours)
                ? AttendancePhase.MissingClockOut
                : AttendancePhase.Working;
        }
        else if (now < assignment.StartsAt.AddMinutes(-ClockInEarlyMinutes))
        {
            phase = AttendancePhase.Upcoming;
        }
        else if (now < assignment.EndsAt)
        {
            phase = AttendancePhase.Open;
        }
        else
        {
            phase = AttendancePhase.Absent;
        }

        return new AttendanceState(phase, isLate, isEarlyLeave, lateMinutes, earlyLeaveMinutes);
    }
}
