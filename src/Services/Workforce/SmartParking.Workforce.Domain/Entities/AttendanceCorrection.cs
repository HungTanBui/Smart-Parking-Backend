using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

public class AttendanceCorrection
{
    public Guid Id { get; private set; }
    public Guid ShiftAssignmentId { get; private set; }
    public Guid StaffUserId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public DateTimeOffset? RequestedClockIn { get; private set; }
    public DateTimeOffset? RequestedClockOut { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public CorrectionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewNote { get; private set; }

    public ShiftAssignment ShiftAssignment { get; private set; } = null!;

    private AttendanceCorrection()
    {
    }

    /// <summary>
    /// Creates a pending attendance correction request.
    /// </summary>
    /// <param name="shiftAssignmentId">The shift assignment identifier.</param>
    /// <param name="staffUserId">The requesting staff user identifier.</param>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="requestedClockIn">The optional requested clock-in time.</param>
    /// <param name="requestedClockOut">The optional requested clock-out time.</param>
    /// <param name="reason">The correction reason.</param>
    /// <param name="createdAt">The UTC creation timestamp.</param>
    /// <returns>A pending correction request.</returns>
    public static AttendanceCorrection Create(
        Guid shiftAssignmentId,
        Guid staffUserId,
        Guid parkingLotId,
        DateTimeOffset? requestedClockIn,
        DateTimeOffset? requestedClockOut,
        string reason,
        DateTimeOffset createdAt)
    {
        if (shiftAssignmentId == Guid.Empty)
        {
            throw new ArgumentException("Shift assignment ID is required.", nameof(shiftAssignmentId));
        }

        if (staffUserId == Guid.Empty)
        {
            throw new ArgumentException("Staff user ID is required.", nameof(staffUserId));
        }

        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        if (!requestedClockIn.HasValue && !requestedClockOut.HasValue)
        {
            throw new ArgumentException("At least one requested attendance time is required.", nameof(requestedClockIn));
        }

        if (requestedClockIn.HasValue && requestedClockOut.HasValue && requestedClockIn.Value > requestedClockOut.Value)
        {
            throw new ArgumentException("Requested clock-in cannot be after clock-out.", nameof(requestedClockOut));
        }

        var trimmedReason = reason?.Trim();
        if (trimmedReason is null || trimmedReason.Length is < 5 or > 500)
        {
            throw new ArgumentException("Correction reason must contain between 5 and 500 characters.", nameof(reason));
        }

        return new AttendanceCorrection
        {
            Id = Guid.NewGuid(),
            ShiftAssignmentId = shiftAssignmentId,
            StaffUserId = staffUserId,
            ParkingLotId = parkingLotId,
            RequestedClockIn = requestedClockIn?.ToUniversalTime(),
            RequestedClockOut = requestedClockOut?.ToUniversalTime(),
            Reason = trimmedReason,
            Status = CorrectionStatus.Pending,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// Approves the pending correction request.
    /// </summary>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    /// <param name="note">Optional review note.</param>
    public void Approve(Guid by, DateTimeOffset at, string? note)
    {
        Review(CorrectionStatus.Approved, by, at, note);
    }

    /// <summary>
    /// Rejects the pending correction request.
    /// </summary>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    /// <param name="note">The rejection note.</param>
    public void Reject(Guid by, DateTimeOffset at, string? note)
    {
        Review(CorrectionStatus.Rejected, by, at, note);
    }

    /// <summary>
    /// Applies common correction review metadata.
    /// </summary>
    /// <param name="status">The terminal review status.</param>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    /// <param name="note">Optional review note.</param>
    private void Review(CorrectionStatus status, Guid by, DateTimeOffset at, string? note)
    {
        if (by == Guid.Empty)
        {
            throw new ArgumentException("Reviewer ID is required.", nameof(by));
        }

        if (note?.Trim().Length > 500)
        {
            throw new ArgumentException("Review note cannot exceed 500 characters.", nameof(note));
        }

        Status = status;
        ReviewedBy = by;
        ReviewedAt = at.ToUniversalTime();
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
