using System.Globalization;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

// Response shapes shared by the shift, schedule and attendance endpoints (manager and staff side).
// Instants are UTC DateTime (serialised with Z), work dates "yyyy-MM-dd", shift times "HH:mm",
// enums as their names - same conventions as the rest of the Parking API.

/// <summary>
/// Shift template response DTO.
/// </summary>
/// <param name="Id">The shift identifier.</param>
/// <param name="Name">The shift name.</param>
/// <param name="StartTime">The Vietnam local start time formatted as HH:mm.</param>
/// <param name="EndTime">The Vietnam local end time formatted as HH:mm.</param>
/// <param name="BreakMinutes">The unpaid break duration in minutes.</param>
/// <param name="BreakStartTime">The optional break start time formatted as HH:mm.</param>
/// <param name="BreakEndTime">The optional break end time formatted as HH:mm.</param>
/// <param name="PaidMinutes">The paid duration in minutes.</param>
/// <param name="IsActive">Whether the shift is active.</param>
public sealed record ShiftDto(
    Guid Id,
    string Name,
    string StartTime,
    string EndTime,
    int BreakMinutes,
    string? BreakStartTime,
    string? BreakEndTime,
    int PaidMinutes,
    bool IsActive)
{
    /// <summary>
    /// Maps a <see cref="Shift"/> entity to a <see cref="ShiftDto"/>.
    /// </summary>
    /// <param name="shift">The shift entity.</param>
    /// <returns>The mapped shift DTO.</returns>
    public static ShiftDto From(Shift shift) => new(
        shift.Id,
        shift.Name,
        ShiftFormat.Time(shift.StartTime),
        ShiftFormat.Time(shift.EndTime),
        shift.BreakMinutes,
        shift.BreakStartTime is { } breakStart ? ShiftFormat.Time(breakStart) : null,
        shift.BreakStartTime is { } start ? ShiftFormat.Time(start.AddMinutes(shift.BreakMinutes)) : null,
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
/// <param name="Id">The assignment identifier.</param>
/// <param name="ShiftId">The shift template identifier.</param>
/// <param name="ShiftName">The shift name.</param>
/// <param name="StaffUserId">The assigned staff user identifier.</param>
/// <param name="WorkDate">The Vietnam work date formatted as yyyy-MM-dd.</param>
/// <param name="Position">The snapshotted duty position name.</param>
/// <param name="Note">The optional assignment note.</param>
/// <param name="StartsAt">The scheduled UTC start timestamp.</param>
/// <param name="EndsAt">The scheduled UTC end timestamp.</param>
/// <param name="BreakMinutes">The unpaid break duration in minutes.</param>
/// <param name="BreakStartsAt">The optional UTC break start timestamp.</param>
/// <param name="BreakEndsAt">The optional UTC break end timestamp.</param>
/// <param name="LotName">The parking lot display name, when requested.</param>
/// <param name="Attendance">The attendance summary, if clocked in or recorded.</param>
/// <param name="Phase">The evaluated attendance phase.</param>
/// <param name="IsLate">Whether the staff member clocked in late.</param>
/// <param name="LateMinutes">The number of late minutes.</param>
/// <param name="IsEarlyLeave">Whether the staff member clocked out early.</param>
/// <param name="EarlyLeaveMinutes">The number of early-leave minutes.</param>
/// <param name="IsMissingClockIn">Whether the shift is running for 15+ minutes without a clock-in.</param>
public sealed record AssignmentDto(
    Guid Id,
    Guid ShiftId,
    string ShiftName,
    Guid StaffUserId,
    string WorkDate,
    string Position,
    string? Note,
    DateTime StartsAt,
    DateTime EndsAt,
    int BreakMinutes,
    DateTime? BreakStartsAt,
    DateTime? BreakEndsAt,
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
    /// <param name="assignment">The shift assignment entity.</param>
    /// <param name="shiftName">The shift name.</param>
    /// <param name="attendance">The optional attendance entity.</param>
    /// <param name="now">The current server timestamp.</param>
    /// <param name="lotName">The optional parking lot name.</param>
    /// <returns>The mapped assignment DTO.</returns>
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
            assignment.PositionName,
            assignment.Note,
            assignment.StartsAt.UtcDateTime,
            assignment.EndsAt.UtcDateTime,
            assignment.BreakMinutes,
            assignment.BreakStartsAt?.UtcDateTime,
            assignment.BreakStartsAt?.AddMinutes(assignment.BreakMinutes).UtcDateTime,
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
/// <param name="Id">The correction identifier.</param>
/// <param name="StaffName">The staff member's display name.</param>
/// <param name="RequestedClockIn">The requested UTC clock-in timestamp.</param>
/// <param name="RequestedClockOut">The requested UTC clock-out timestamp.</param>
/// <param name="Reason">The correction reason.</param>
/// <param name="CreatedAt">The UTC creation timestamp.</param>
public sealed record CorrectionDto(
    Guid Id,
    string? StaffName,
    DateTime? RequestedClockIn,
    DateTime? RequestedClockOut,
    string Reason,
    DateTime CreatedAt)
{
    /// <summary>
    /// Maps an <see cref="AttendanceCorrection"/> entity to a <see cref="CorrectionDto"/>.
    /// </summary>
    /// <param name="correction">The attendance correction entity.</param>
    /// <param name="staffName">The optional staff member's display name.</param>
    /// <returns>The mapped correction DTO.</returns>
    public static CorrectionDto From(AttendanceCorrection correction, string? staffName = null) => new(
        correction.Id,
        staffName,
        correction.RequestedClockIn?.UtcDateTime,
        correction.RequestedClockOut?.UtcDateTime,
        correction.Reason,
        correction.CreatedAt.UtcDateTime);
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
