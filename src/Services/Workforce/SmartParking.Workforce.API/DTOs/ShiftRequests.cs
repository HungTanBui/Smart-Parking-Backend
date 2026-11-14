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
