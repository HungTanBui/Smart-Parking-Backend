using System.Globalization;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Response shapes shared by the shift, schedule and attendance endpoints (manager and staff side).
/// Instants are UTC <see cref="DateTime"/> (serialised with Z), work dates "yyyy-MM-dd", shift times "HH:mm",
/// enums as their names – same conventions as the rest of the Parking API.
/// </summary>
public sealed record ShiftDto(
    Guid Id,
    string Name,
    string StartTime,
    string EndTime,
    int BreakMinutes,
    string? BreakStartTime,
    string? BreakEndTime,
    bool IsOvernight,
    int PaidMinutes,
    bool IsActive)
{
    public static ShiftDto From(Shift shift) => new(
        shift.Id,
        shift.Name,
        ShiftFormat.Time(shift.StartTime),
        ShiftFormat.Time(shift.EndTime),
        shift.BreakMinutes,
        shift.BreakStartTime is { } breakStart ? ShiftFormat.Time(breakStart) : null,
        shift.BreakStartTime is { } start ? ShiftFormat.Time(start.AddMinutes(shift.BreakMinutes)) : null,
        shift.EndTime <= shift.StartTime,
        ShiftFormat.PaidMinutes(shift.StartTime, shift.EndTime, shift.BreakMinutes),
        shift.IsActive);
}

/// <summary>Clock-in / clock-out facts of one assignment, null fields until they happen.</summary>
public sealed record AttendanceSummaryDto(
    DateTime? ClockInAt,
    DateTime? ClockOutAt,
    bool ClockInOutsideGeofence,
    bool ClockOutOutsideGeofence,
    string ClockInFace,
    string ClockOutFace,
    string ReviewStatus,
    int WorkedMinutes,
    int NightMinutes);

/// <summary>One staff member on one shift on one work date, with the attendance state evaluated "now".</summary>
public sealed record AssignmentDto(
    Guid Id,
    Guid ShiftId,
    string ShiftName,
    Guid StaffUserId,
    string WorkDate,
    Guid PositionId,
    string Position,
    string? Note,
    DateTime StartsAt,
    DateTime EndsAt,
    int BreakMinutes,
    DateTime? BreakStartsAt,
    DateTime? BreakEndsAt,
    Guid LotId,
    string? LotName,
    AttendanceSummaryDto? Attendance,
    string Phase,
    bool IsLate,
    int LateMinutes,
    bool IsEarlyLeave,
    int EarlyLeaveMinutes,
    bool IsMissingClockIn = false)
{
    /// <summary>Minutes after the shift start without a clock-in before <see cref="IsMissingClockIn"/> turns on.</summary>
    public const int MissingClockInAfterMinutes = 15;

    /// <summary>Builds the DTO; <paramref name="shiftName"/> / <paramref name="lotName"/> come from the caller's lookups.</summary>
    public static AssignmentDto From(
        ShiftAssignment assignment,
        string shiftName,
        Attendance? attendance,
        DateTimeOffset now,
        string? lotName = null)
    {
        var state = ShiftClock.Evaluate(assignment, attendance, now);
        // Not clocked in 15+ minutes after the start of a shift that is still running: the manager is alerted and the calendar marks it red.
        var isMissingClockIn = attendance?.ClockInAt == null && now >= assignment.StartsAt.AddMinutes(MissingClockInAfterMinutes) && now < assignment.EndsAt;
        return new AssignmentDto(
            assignment.Id,
            assignment.ShiftId,
            shiftName,
            assignment.StaffUserId,
            ShiftFormat.Date(assignment.WorkDate),
            assignment.PositionId,
            assignment.PositionName,
            assignment.Note,
            assignment.StartsAt.UtcDateTime,
            assignment.EndsAt.UtcDateTime,
            assignment.BreakMinutes,
            assignment.BreakStartsAt?.UtcDateTime,
            assignment.BreakStartsAt?.AddMinutes(assignment.BreakMinutes).UtcDateTime,
            assignment.ParkingLotId,
            lotName,
            attendance == null ? null : SummaryOf(assignment, attendance),
            state.Phase.ToString(),
            state.IsLate,
            state.LateMinutes,
            state.IsEarlyLeave,
            state.EarlyLeaveMinutes,
            isMissingClockIn);
    }

    public static AttendanceSummaryDto SummaryOf(ShiftAssignment assignment, Attendance attendance)
    {
        var worked = attendance is { ClockInAt: { } clockIn, ClockOutAt: { } clockOut }
            ? ShiftClock.PaidWorkedMinutes(assignment, clockIn, clockOut)
            : 0;
        var night = attendance is { ClockInAt: { } inAt, ClockOutAt: { } outAt }
            ? ShiftClock.PaidNightMinutes(assignment, inAt, outAt)
            : 0;
        return new AttendanceSummaryDto(
            attendance.ClockInAt?.UtcDateTime,
            attendance.ClockOutAt?.UtcDateTime,
            attendance.ClockInOutsideGeofence,
            attendance.ClockOutOutsideGeofence,
            attendance.ClockInFace.ToString(),
            attendance.ClockOutFace.ToString(),
            attendance.ReviewStatus.ToString(),
            worked,
            night);
    }
}

/// <summary>A staff member's request to fix their clock-in / clock-out times.</summary>
public sealed record CorrectionDto(
    Guid Id,
    Guid AssignmentId,
    Guid StaffUserId,
    string? StaffName,
    DateTime? RequestedClockIn,
    DateTime? RequestedClockOut,
    string Reason,
    string Status,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? ReviewNote)
{
    public static CorrectionDto From(AttendanceCorrection correction, string? staffName = null) => new(
        correction.Id,
        correction.ShiftAssignmentId,
        correction.StaffUserId,
        staffName,
        correction.RequestedClockIn?.UtcDateTime,
        correction.RequestedClockOut?.UtcDateTime,
        correction.Reason,
        correction.Status.ToString(),
        correction.CreatedAt.UtcDateTime,
        correction.ReviewedAt?.UtcDateTime,
        correction.ReviewNote);
}

/// <summary>Formatting helpers so every endpoint prints dates / times the same way.</summary>
public static class ShiftFormat
{
    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Shift length (overnight wraps past midnight) minus the unpaid break.</summary>
    public static int PaidMinutes(TimeOnly start, TimeOnly end, int breakMinutes)
    {
        var length = end > start ? end - start : TimeSpan.FromHours(24) - (start - end);
        return Math.Max(0, (int)length.TotalMinutes - breakMinutes);
    }

    /// <summary>Today's date in Vietnam (UTC+7) for <paramref name="now"/>.</summary>
    public static DateOnly VietnamToday(DateTimeOffset now) =>
        DateOnly.FromDateTime(now.ToOffset(ShiftClock.VietnamOffset).DateTime);
}
