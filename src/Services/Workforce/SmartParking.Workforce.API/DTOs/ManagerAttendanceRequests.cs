namespace SmartParking.Workforce.API.DTOs;

/// <summary>
/// Request body for editing an assignment's clock-in and/or clock-out times.
/// </summary>
public sealed record EditAttendanceRequest(
    DateTimeOffset? ClockInAt,
    DateTimeOffset? ClockOutAt,
    string? Reason);

/// <summary>
/// Request body for batch-approving attendance rows.
/// </summary>
public sealed record ApproveAttendancesRequest(
    IReadOnlyList<Guid>? AssignmentIds,
    string? Note = null);

/// <summary>
/// Request body for approving or rejecting an attendance correction request.
/// </summary>
public sealed record ReviewCorrectionRequest(string? Note = null);

/// <summary>
/// Request body for locking an attendance period.
/// </summary>
public sealed record LockAttendancePeriodRequest(
    DateOnly? From = null,
    DateOnly? To = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null)
{
    /// <summary>
    /// Gets the resolved start date from either <see cref="From"/> or <see cref="FromDate"/>.
    /// </summary>
    public DateOnly? ResolvedFrom => From ?? FromDate;

    /// <summary>
    /// Gets the resolved end date from either <see cref="To"/> or <see cref="ToDate"/>.
    /// </summary>
    public DateOnly? ResolvedTo => To ?? ToDate;
}
