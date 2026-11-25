namespace SmartParking.Workforce.API.DTOs;

/// <summary>
/// Location and optional face evidence submitted for a staff clock action.
/// </summary>
public sealed class StaffClockRequest
{
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public IReadOnlyList<string>? FaceImages { get; init; }
    public string? Challenge { get; init; }
}

/// <summary>
/// Requested replacement attendance times and their explanation.
/// </summary>
public sealed class SubmitAttendanceCorrectionRequest
{
    public DateTimeOffset? RequestedClockIn { get; init; }
    public DateTimeOffset? RequestedClockOut { get; init; }
    public string Reason { get; init; } = string.Empty;
}
