using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Staff member summary for the parking lot schedule.
/// </summary>
/// <param name="StaffUserId">The staff user identifier.</param>
/// <param name="FullName">The staff member full name from Identity.</param>
public sealed record ScheduleStaffDto(Guid StaffUserId, string? FullName);

/// <summary>
/// Schedule view of a parking lot for a work date range.
/// </summary>
/// <param name="From">The start work date formatted as yyyy-MM-dd.</param>
/// <param name="To">The end work date formatted as yyyy-MM-dd.</param>
/// <param name="Staff">Staff members currently active on duty at the lot.</param>
/// <param name="Assignments">Assignments in the date range with evaluated attendance phase.</param>
public sealed record ScheduleDto(
    string From,
    string To,
    IReadOnlyList<ScheduleStaffDto> Staff,
    IReadOnlyList<AssignmentDto> Assignments);
