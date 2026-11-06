using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Entities;

public class Attendance
{
    public Guid Id { get; private set; }
    public Guid ShiftAssignmentId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public Guid StaffUserId { get; private set; }
    public DateTimeOffset? ClockInAt { get; private set; }
    public DateTimeOffset? ClockOutAt { get; private set; }
    public decimal? ClockInLatitude { get; private set; }
    public decimal? ClockInLongitude { get; private set; }
    public double? ClockInDistanceMeters { get; private set; }
    public bool ClockInOutsideGeofence { get; private set; }
    public decimal? ClockOutLatitude { get; private set; }
    public decimal? ClockOutLongitude { get; private set; }
    public double? ClockOutDistanceMeters { get; private set; }
    public bool ClockOutOutsideGeofence { get; private set; }
    public FaceCheck ClockInFace { get; private set; }
    public double? ClockInFaceScore { get; private set; }
    public FaceCheck ClockOutFace { get; private set; }
    public double? ClockOutFaceScore { get; private set; }
    public AttendanceReviewStatus ReviewStatus { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewNote { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public ShiftAssignment ShiftAssignment { get; private set; } = null!;

    private Attendance()
    {
    }

    /// <summary>
    /// Creates an empty attendance record for a shift assignment.
    /// </summary>
    /// <param name="shiftAssignmentId">The shift assignment identifier.</param>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="createdAt">The UTC creation timestamp.</param>
    /// <returns>A new attendance record.</returns>
    public static Attendance Create(Guid shiftAssignmentId, Guid parkingLotId, Guid staffUserId, DateTimeOffset createdAt)
    {
        if (shiftAssignmentId == Guid.Empty)
        {
            throw new ArgumentException("Shift assignment ID is required.", nameof(shiftAssignmentId));
        }

        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        if (staffUserId == Guid.Empty)
        {
            throw new ArgumentException("Staff user ID is required.", nameof(staffUserId));
        }

        var utc = createdAt.ToUniversalTime();
        return new Attendance
        {
            Id = Guid.NewGuid(),
            ShiftAssignmentId = shiftAssignmentId,
            ParkingLotId = parkingLotId,
            StaffUserId = staffUserId,
            ClockInFace = FaceCheck.NotChecked,
            ClockOutFace = FaceCheck.NotChecked,
            ReviewStatus = AttendanceReviewStatus.PendingReview,
            CreatedAt = utc,
            UpdatedAt = utc
        };
    }

    /// <summary>
    /// Records the clock-in evidence and derives its initial review status.
    /// </summary>
    /// <param name="at">The server clock-in timestamp.</param>
    /// <param name="latitude">The submitted latitude.</param>
    /// <param name="longitude">The submitted longitude.</param>
    /// <param name="distanceMeters">The calculated distance from the lot.</param>
    /// <param name="outsideGeofence">Whether the evidence is outside the geofence.</param>
    /// <param name="face">The face verification result.</param>
    /// <param name="faceScore">The optional face verification score.</param>
    public void ClockIn(
        DateTimeOffset at,
        decimal? latitude,
        decimal? longitude,
        double? distanceMeters,
        bool outsideGeofence,
        FaceCheck face,
        double? faceScore)
    {
        ClockInAt = at.ToUniversalTime();
        ClockInLatitude = latitude;
        ClockInLongitude = longitude;
        ClockInDistanceMeters = distanceMeters;
        ClockInOutsideGeofence = outsideGeofence;
        ClockInFace = face;
        ClockInFaceScore = faceScore;
        ReviewStatus = !outsideGeofence && face == FaceCheck.Matched
            ? AttendanceReviewStatus.AutoApproved
            : AttendanceReviewStatus.PendingReview;
        ClearReview();
        UpdatedAt = ClockInAt.Value;
    }

    /// <summary>
    /// Records the clock-out evidence and marks the record pending when either check is not trusted.
    /// </summary>
    /// <param name="at">The server clock-out timestamp.</param>
    /// <param name="latitude">The submitted latitude.</param>
    /// <param name="longitude">The submitted longitude.</param>
    /// <param name="distanceMeters">The calculated distance from the lot.</param>
    /// <param name="outsideGeofence">Whether the evidence is outside the geofence.</param>
    /// <param name="face">The face verification result.</param>
    /// <param name="faceScore">The optional face verification score.</param>
    public void ClockOut(
        DateTimeOffset at,
        decimal? latitude,
        decimal? longitude,
        double? distanceMeters,
        bool outsideGeofence,
        FaceCheck face,
        double? faceScore)
    {
        ClockOutAt = at.ToUniversalTime();
        ClockOutLatitude = latitude;
        ClockOutLongitude = longitude;
        ClockOutDistanceMeters = distanceMeters;
        ClockOutOutsideGeofence = outsideGeofence;
        ClockOutFace = face;
        ClockOutFaceScore = faceScore;
        if (outsideGeofence || face != FaceCheck.Matched)
        {
            ReviewStatus = AttendanceReviewStatus.PendingReview;
            ClearReview();
        }

        UpdatedAt = ClockOutAt.Value;
    }

    /// <summary>
    /// Replaces attendance times during a manager or approved-correction edit.
    /// </summary>
    /// <param name="clockIn">The replacement clock-in timestamp.</param>
    /// <param name="clockOut">The replacement clock-out timestamp.</param>
    /// <param name="updatedAt">The UTC edit timestamp.</param>
    public void SetTimes(DateTimeOffset? clockIn, DateTimeOffset? clockOut, DateTimeOffset updatedAt)
    {
        if (clockIn.HasValue && clockOut.HasValue && clockIn.Value > clockOut.Value)
        {
            throw new ArgumentException("Clock-in cannot be after clock-out.", nameof(clockOut));
        }

        ClockInAt = clockIn?.ToUniversalTime();
        ClockOutAt = clockOut?.ToUniversalTime();
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    /// <summary>
    /// Records a manager approval.
    /// </summary>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    /// <param name="note">Optional review note.</param>
    public void Approve(Guid by, DateTimeOffset at, string? note)
    {
        if (by == Guid.Empty)
        {
            throw new ArgumentException("Reviewer ID is required.", nameof(by));
        }

        if (note?.Trim().Length > 500)
        {
            throw new ArgumentException("Review note cannot exceed 500 characters.", nameof(note));
        }

        ReviewStatus = AttendanceReviewStatus.Approved;
        ReviewedBy = by;
        ReviewedAt = at.ToUniversalTime();
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedAt = ReviewedAt.Value;
    }

    /// <summary>
    /// Returns the attendance record to pending review.
    /// </summary>
    /// <param name="updatedAt">The UTC update timestamp.</param>
    public void MarkPending(DateTimeOffset updatedAt)
    {
        ReviewStatus = AttendanceReviewStatus.PendingReview;
        ClearReview();
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    /// <summary>
    /// Clears prior manual review metadata.
    /// </summary>
    private void ClearReview()
    {
        ReviewedBy = null;
        ReviewedAt = null;
        ReviewNote = null;
    }
}
