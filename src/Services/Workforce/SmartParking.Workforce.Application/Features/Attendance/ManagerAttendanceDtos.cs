using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// One shift assignment row on the manager attendance board.
/// </summary>
/// <param name="AssignmentId">The shift assignment identifier.</param>
/// <param name="FullName">The staff member's display name.</param>
/// <param name="WorkDate">The Vietnam work date formatted as yyyy-MM-dd.</param>
/// <param name="ShiftName">The shift name.</param>
/// <param name="StartsAt">The scheduled UTC start timestamp.</param>
/// <param name="EndsAt">The scheduled UTC end timestamp.</param>
/// <param name="ClockInAt">The UTC clock-in timestamp, if recorded.</param>
/// <param name="ClockOutAt">The UTC clock-out timestamp, if recorded.</param>
/// <param name="Phase">The evaluated attendance phase.</param>
/// <param name="IsLate">Whether the staff member clocked in late.</param>
/// <param name="LateMinutes">The number of late minutes.</param>
/// <param name="IsEarlyLeave">Whether the staff member clocked out early.</param>
/// <param name="EarlyLeaveMinutes">The number of early-leave minutes.</param>
/// <param name="WorkedMinutes">The paid worked duration in minutes.</param>
/// <param name="ClockInOutsideGeofence">Whether clock-in occurred outside the geofence.</param>
/// <param name="ClockOutOutsideGeofence">Whether clock-out occurred outside the geofence.</param>
/// <param name="ClockInFace">The clock-in face verification status.</param>
/// <param name="ClockOutFace">The clock-out face verification status.</param>
/// <param name="ReviewStatus">The attendance review status.</param>
/// <param name="HasPendingCorrection">Whether a pending correction exists for this assignment.</param>
/// <param name="IsLocked">Whether the assignment work date is covered by a period lock.</param>
public sealed record AttendanceRowDto(
    Guid AssignmentId,
    string? FullName,
    string WorkDate,
    string ShiftName,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime? ClockInAt,
    DateTime? ClockOutAt,
    string Phase,
    bool IsLate,
    int LateMinutes,
    bool IsEarlyLeave,
    int EarlyLeaveMinutes,
    int WorkedMinutes,
    bool ClockInOutsideGeofence,
    bool ClockOutOutsideGeofence,
    string? ClockInFace,
    string? ClockOutFace,
    string? ReviewStatus,
    bool HasPendingCorrection,
    bool IsLocked)
{
    /// <summary>
    /// Builds an <see cref="AttendanceRowDto"/> from an assignment, its optional attendance record, and evaluated clock state.
    /// </summary>
    /// <param name="assignment">The shift assignment snapshot.</param>
    /// <param name="shiftName">The shift name.</param>
    /// <param name="attendance">The optional attendance record.</param>
    /// <param name="fullName">The staff member's display name from Identity.</param>
    /// <param name="hasPendingCorrection">Whether a pending correction exists for this assignment.</param>
    /// <param name="isLocked">Whether the assignment work date is covered by a period lock.</param>
    /// <param name="now">The current server timestamp.</param>
    /// <returns>The mapped attendance board row.</returns>
    public static AttendanceRowDto From(
        ShiftAssignment assignment,
        string shiftName,
        Attendance? attendance,
        string? fullName,
        bool hasPendingCorrection,
        bool isLocked,
        DateTimeOffset now)
    {
        var state = ShiftClock.Evaluate(assignment, attendance, now);
        var workedMinutes = attendance is { ClockInAt: { } clockIn, ClockOutAt: { } clockOut }
            ? ShiftClock.PaidWorkedMinutes(assignment, clockIn, clockOut)
            : 0;

        return new AttendanceRowDto(
            assignment.Id,
            fullName,
            ShiftFormat.Date(assignment.WorkDate),
            shiftName,
            assignment.StartsAt.UtcDateTime,
            assignment.EndsAt.UtcDateTime,
            attendance?.ClockInAt?.UtcDateTime,
            attendance?.ClockOutAt?.UtcDateTime,
            state.Phase.ToString(),
            state.IsLate,
            state.LateMinutes,
            state.IsEarlyLeave,
            state.EarlyLeaveMinutes,
            workedMinutes,
            attendance?.ClockInOutsideGeofence ?? false,
            attendance?.ClockOutOutsideGeofence ?? false,
            attendance?.ClockInFace.ToString(),
            attendance?.ClockOutFace.ToString(),
            attendance?.ReviewStatus.ToString(),
            hasPendingCorrection,
            isLocked);
    }
}

/// <summary>
/// One entry in the attendance time change log for an assignment.
/// </summary>
/// <param name="Id">The change log identifier.</param>
/// <param name="ChangedAt">The UTC timestamp when the change occurred.</param>
/// <param name="OldClockIn">The previous UTC clock-in timestamp.</param>
/// <param name="OldClockOut">The previous UTC clock-out timestamp.</param>
/// <param name="NewClockIn">The new UTC clock-in timestamp.</param>
/// <param name="NewClockOut">The new UTC clock-out timestamp.</param>
/// <param name="Reason">The change reason.</param>
/// <param name="Source">The change source.</param>
public sealed record AttendanceChangeLogDto(
    Guid Id,
    DateTime ChangedAt,
    DateTime? OldClockIn,
    DateTime? OldClockOut,
    DateTime? NewClockIn,
    DateTime? NewClockOut,
    string Reason,
    string Source)
{
    /// <summary>
    /// Maps a domain <see cref="AttendanceChangeLog"/> to a <see cref="AttendanceChangeLogDto"/>.
    /// </summary>
    /// <param name="log">The domain change log entry.</param>
    /// <returns>The mapped DTO.</returns>
    public static AttendanceChangeLogDto From(AttendanceChangeLog log) => new(
        log.Id,
        log.ChangedAt.UtcDateTime,
        log.OldClockIn?.UtcDateTime,
        log.OldClockOut?.UtcDateTime,
        log.NewClockIn?.UtcDateTime,
        log.NewClockOut?.UtcDateTime,
        log.Reason,
        log.Source.ToString());
}

/// <summary>
/// Result of a batch attendance approval request.
/// </summary>
public sealed record ApproveAttendancesResultDto(int Approved, int Skipped);

/// <summary>
/// Aggregated attendance figures for one staff member over a date range.
/// </summary>
public sealed record StaffAttendanceSummaryDto(
    Guid StaffUserId,
    string? FullName,
    int Shifts,
    int WorkedMinutes,
    int NightMinutes,
    int LateCount,
    int EarlyLeaveCount,
    int AbsentCount,
    int MissingClockOutCount,
    int PendingCount);

/// <summary>
/// Generated UTF-8 CSV payload and download file name for the attendance summary export.
/// </summary>
public sealed record AttendanceCsvFileDto(byte[] Content, string FileName);

/// <summary>
/// Response DTO for a locked attendance period.
/// </summary>
/// <param name="Id">The period lock identifier.</param>
/// <param name="From">The inclusive start date formatted as yyyy-MM-dd.</param>
/// <param name="To">The inclusive end date formatted as yyyy-MM-dd.</param>
/// <param name="LockedAt">The UTC timestamp when the period was locked.</param>
public sealed record AttendancePeriodLockDto(
    Guid Id,
    string From,
    string To,
    DateTime LockedAt)
{
    /// <summary>
    /// Maps a domain <see cref="AttendancePeriodLock"/> to an <see cref="AttendancePeriodLockDto"/>.
    /// </summary>
    /// <param name="periodLock">The domain period lock entity.</param>
    /// <returns>The mapped DTO.</returns>
    public static AttendancePeriodLockDto FromEntity(AttendancePeriodLock periodLock)
    {
        var from = ShiftFormat.Date(periodLock.FromDate);
        var to = ShiftFormat.Date(periodLock.ToDate);
        return new AttendancePeriodLockDto(
            periodLock.Id,
            from,
            to,
            periodLock.LockedAt.UtcDateTime);
    }
}

/// <summary>
/// Shared date-range resolution and time-window validation helpers for manager attendance use cases.
/// </summary>
public static class ManagerAttendanceRules
{
    public const int EarlyEditBufferHours = 2;
    public const int LateEditBufferHours = 4;

    /// <summary>
    /// Resolves an optional date range, defaulting to the current Vietnam week (Monday through Sunday).
    /// </summary>
    /// <param name="from">Optional start date.</param>
    /// <param name="to">Optional end date.</param>
    /// <param name="now">The current server timestamp.</param>
    /// <returns>The resolved inclusive date range.</returns>
    public static (DateOnly From, DateOnly To) ResolveDateRange(DateOnly? from, DateOnly? to, DateTimeOffset now)
    {
        if (from.HasValue && to.HasValue)
        {
            return (from.Value, to.Value);
        }

        var today = ShiftFormat.VietnamToday(now);
        var offsetFromMonday = ((int)today.DayOfWeek + 6) % 7;
        var monday = today.AddDays(-offsetFromMonday);
        var sunday = monday.AddDays(6);

        var actualFrom = from ?? (to.HasValue ? to.Value.AddDays(-6) : monday);
        var actualTo = to ?? (from.HasValue ? from.Value.AddDays(6) : sunday);
        return (actualFrom, actualTo);
    }

    /// <summary>
    /// Validates replacement clock-in and clock-out timestamps against the assignment's allowed edit window
    /// (<c>StartsAt - 2h</c> to <c>EndsAt + 4h</c>) and chronological order.
    /// </summary>
    /// <param name="assignment">The shift assignment being edited.</param>
    /// <param name="clockIn">The effective clock-in time.</param>
    /// <param name="clockOut">The effective clock-out time.</param>
    public static void ValidateEditableTimes(
        ShiftAssignment assignment,
        DateTimeOffset? clockIn,
        DateTimeOffset? clockOut)
    {
        if (!clockIn.HasValue && !clockOut.HasValue)
        {
            throw new BusinessRuleException(ShiftMessages.AttendanceTimeInvalid, ShiftMessages.AttendanceTimeInvalidCode);
        }

        var minAllowed = assignment.StartsAt.AddHours(-EarlyEditBufferHours);
        var maxAllowed = assignment.EndsAt.AddHours(LateEditBufferHours);

        if (clockIn.HasValue && (clockIn.Value < minAllowed || clockIn.Value > maxAllowed))
        {
            throw new BusinessRuleException(ShiftMessages.AttendanceTimeInvalid, ShiftMessages.AttendanceTimeInvalidCode);
        }

        if (clockOut.HasValue && (clockOut.Value < minAllowed || clockOut.Value > maxAllowed))
        {
            throw new BusinessRuleException(ShiftMessages.AttendanceTimeInvalid, ShiftMessages.AttendanceTimeInvalidCode);
        }

        if (clockIn.HasValue && clockOut.HasValue && clockIn.Value > clockOut.Value)
        {
            throw new BusinessRuleException(ShiftMessages.AttendanceTimeInvalid, ShiftMessages.AttendanceTimeInvalidCode);
        }
    }
}
