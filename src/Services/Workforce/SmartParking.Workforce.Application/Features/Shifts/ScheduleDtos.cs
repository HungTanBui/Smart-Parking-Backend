using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Staff member summary for the parking lot schedule.
/// </summary>
/// <param name="StaffUserId">The staff user identifier.</param>
/// <param name="FullName">The staff member full name from Identity.</param>
public sealed record ScheduleStaffDto(Guid StaffUserId, string? FullName);

/// <summary>
/// An open shift vacancy shown on the parking lot schedule until filled or dismissed.
/// </summary>
/// <param name="Id">The vacancy identifier.</param>
/// <param name="ShiftId">The shift template identifier.</param>
/// <param name="ShiftName">The snapshotted shift name.</param>
/// <param name="WorkDate">The Vietnam work date formatted as yyyy-MM-dd.</param>
/// <param name="StartsAt">The shift start timestamp.</param>
/// <param name="EndsAt">The shift end timestamp.</param>
/// <param name="PositionId">The duty position identifier.</param>
/// <param name="PositionName">The snapshotted duty position name.</param>
/// <param name="FormerStaffUserId">The staff member who previously held the shift.</param>
/// <param name="FormerStaffName">The former staff member's display name, if known.</param>
/// <param name="Reason">The enum name (<c>Leave</c> or <c>Removed</c>).</param>
/// <param name="ReasonText">Vietnamese description (<c>nghỉ phép</c> or <c>bị gỡ khỏi ca</c>).</param>
public sealed record VacancyDto(
    Guid Id,
    Guid ShiftId,
    string ShiftName,
    string WorkDate,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    Guid PositionId,
    string PositionName,
    Guid FormerStaffUserId,
    string? FormerStaffName,
    string Reason,
    string ReasonText)
{
    /// <summary>
    /// Maps a domain <see cref="ShiftVacancy"/> to a <see cref="VacancyDto"/>.
    /// </summary>
    /// <param name="vacancy">The shift vacancy.</param>
    /// <param name="formerStaffName">The former staff member's full name.</param>
    /// <returns>The mapped vacancy DTO.</returns>
    public static VacancyDto From(ShiftVacancy vacancy, string? formerStaffName) => new(
        vacancy.Id,
        vacancy.ShiftId,
        vacancy.ShiftName,
        ShiftFormat.Date(vacancy.WorkDate),
        vacancy.StartsAt,
        vacancy.EndsAt,
        vacancy.PositionId,
        vacancy.PositionName,
        vacancy.FormerStaffUserId,
        formerStaffName,
        vacancy.Reason.ToString(),
        vacancy.Reason == VacancyReason.Leave ? "nghỉ phép" : "bị gỡ khỏi ca");
}

/// <summary>
/// Schedule view of a parking lot for a work date range.
/// </summary>
/// <param name="From">The start work date formatted as yyyy-MM-dd.</param>
/// <param name="To">The end work date formatted as yyyy-MM-dd.</param>
/// <param name="Staff">Staff members currently active on duty at the lot.</param>
/// <param name="Assignments">Assignments in the date range with evaluated attendance phase.</param>
/// <param name="Warnings">Working-time rules the schedule breaks (rest between shifts, weekly rest, 48 h a week).</param>
/// <param name="Vacancies">Open vacancies of the lot whose work dates fall in the range.</param>
public sealed record ScheduleDto(
    string From,
    string To,
    IReadOnlyList<ScheduleStaffDto> Staff,
    IReadOnlyList<AssignmentDto> Assignments,
    IReadOnlyList<ScheduleWarningDto> Warnings,
    IReadOnlyList<VacancyDto> Vacancies);

/// <summary>A working-time rule a staff member's schedule breaks.</summary>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="Code">SHORT_REST_BETWEEN_SHIFTS, NO_WEEKLY_REST or OVER_WEEKLY_HOURS.</param>
/// <param name="Date">The work date (the Monday for weekly rules), yyyy-MM-dd.</param>
/// <param name="Message">What is wrong, in Vietnamese.</param>
public sealed record ScheduleWarningDto(Guid StaffUserId, string Code, string Date, string Message)
{
    /// <summary>
    /// Maps a warning with its Vietnamese message.
    /// </summary>
    /// <param name="w">The warning.</param>
    /// <returns>The DTO.</returns>
    public static ScheduleWarningDto From(SmartParking.Workforce.Domain.Services.ScheduleWarning w) => w.Kind switch
    {
        SmartParking.Workforce.Domain.Services.ScheduleWarningKind.ShortRestBetweenShifts => new(w.StaffUserId, "SHORT_REST_BETWEEN_SHIFTS",
            ShiftFormat.Date(w.Date), $"Chỉ nghỉ {w.Hours} giờ giữa hai ca (luật yêu cầu ít nhất 12 giờ)."),
        SmartParking.Workforce.Domain.Services.ScheduleWarningKind.NoWeeklyRest => new(w.StaffUserId, "NO_WEEKLY_REST",
            ShiftFormat.Date(w.Date), $"Tuần này không có 24 giờ nghỉ liên tục (dài nhất {w.Hours} giờ)."),
        _ => new(w.StaffUserId, "OVER_WEEKLY_HOURS", ShiftFormat.Date(w.Date), $"Tuần này xếp {w.Hours} giờ, vượt 48 giờ/tuần.")
    };
}
