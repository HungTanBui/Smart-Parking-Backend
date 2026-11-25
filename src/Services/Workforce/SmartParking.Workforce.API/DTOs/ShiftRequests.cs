namespace SmartParking.Workforce.API.DTOs;

/// <summary>
/// Body used to create or update a parking-lot shift.
/// </summary>
public sealed class SaveShiftRequest
{
    public string Name { get; init; } = string.Empty;
    public string StartTime { get; init; } = string.Empty;
    public string EndTime { get; init; } = string.Empty;
    public int BreakMinutes { get; init; }
    public string? BreakStartTime { get; init; }
}

/// <summary>
/// Body used to create or update a duty position of a parking lot.
/// </summary>
public sealed class SaveLotPositionRequest
{
    public string Name { get; init; } = string.Empty;
    public int SortOrder { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Body used to assign a shift to one staff member on multiple work dates.
/// </summary>
public sealed class AssignShiftsRequest
{
    public Guid ShiftId { get; init; }
    public Guid StaffUserId { get; init; }
    public IReadOnlyList<DateOnly> Dates { get; init; } = [];
    public Guid PositionId { get; init; }
    public string? Note { get; init; }
}

/// <summary>
/// Body used to replace the staff member on an unstarted shift assignment.
/// </summary>
public sealed class ReplaceShiftStaffRequest
{
    /// <summary>Gets the replacement staff user identifier.</summary>
    public Guid StaffUserId { get; init; }

    /// <summary>Gets the reason for replacing the current staff member.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// Body used to fill an open shift vacancy with an eligible lot staff member.
/// </summary>
public sealed class FillVacancyRequest
{
    /// <summary>Gets the staff user identifier assigned to the vacancy.</summary>
    public Guid StaffUserId { get; init; }
}
