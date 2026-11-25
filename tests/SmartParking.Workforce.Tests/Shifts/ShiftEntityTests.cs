using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Tests.Shifts;

public class ShiftEntityTests
{
    [Fact]
    public void Create_ValidOvernightShift_TrimsNameAndCalculatesPaidMinutes()
    {
        var shift = Shift.Create(
            Guid.NewGuid(),
            "  Ca đêm  ",
            new TimeOnly(22, 0),
            new TimeOnly(6, 0),
            60,
            ShiftTestData.MiddleBreak(new TimeOnly(22, 0), new TimeOnly(6, 0), 60),
            DateTimeOffset.UtcNow);

        shift.Name.Should().Be("Ca đêm");
        shift.IsOvernight.Should().BeTrue();
        shift.DurationMinutes.Should().Be(480);
        shift.PaidMinutes.Should().Be(420);
    }

    [Theory]
    [InlineData(8, 0, 8, 30, 0)]
    [InlineData(8, 0, 1, 0, 0)]
    [InlineData(8, 0, 8, 0, 0)]
    [InlineData(8, 0, 16, 0, 181)]
    [InlineData(8, 0, 9, 0, 60)]
    public void Create_InvalidDurationOrBreak_ThrowsArgumentException(
        int startHour,
        int startMinute,
        int endHour,
        int endMinute,
        int breakMinutes)
    {
        var act = () => Shift.Create(
            Guid.NewGuid(),
            "Ca lỗi",
            new TimeOnly(startHour, startMinute),
            new TimeOnly(endHour, endMinute),
            breakMinutes,
            ShiftTestData.MiddleBreak(new TimeOnly(startHour, startMinute), new TimeOnly(endHour, endMinute), breakMinutes),
            DateTimeOffset.UtcNow);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Attendance_TrustedClockInAndOut_RemainsAutoApproved()
    {
        var attendance = CreateAttendance();
        var now = DateTimeOffset.UtcNow;

        attendance.ClockIn(now, 10.7m, 106.6m, 20, false, FaceCheck.Matched, 0.99);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.AutoApproved);

        attendance.ClockOut(now.AddHours(8), 10.7m, 106.6m, 25, false, FaceCheck.Matched, 0.98);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.AutoApproved);
    }

    [Theory]
    [InlineData(true, FaceCheck.Matched)]
    [InlineData(false, FaceCheck.Mismatch)]
    [InlineData(false, FaceCheck.NotChecked)]
    [InlineData(false, FaceCheck.Unavailable)]
    public void Attendance_UntrustedClockIn_IsPendingReview(bool outside, FaceCheck face)
    {
        var attendance = CreateAttendance();

        attendance.ClockIn(DateTimeOffset.UtcNow, null, null, null, outside, face, null);

        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);
    }

    [Fact]
    public void Attendance_UntrustedClockOut_ChangesAutoApprovedToPendingReview()
    {
        var attendance = CreateAttendance();
        var now = DateTimeOffset.UtcNow;
        attendance.ClockIn(now, 10.7m, 106.6m, 20, false, FaceCheck.Matched, 0.99);

        attendance.ClockOut(now.AddHours(8), null, null, null, true, FaceCheck.NotChecked, null);

        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);
    }

    [Fact]
    public void Attendance_SafeClockOut_DoesNotClearEarlierPendingReview()
    {
        var attendance = CreateAttendance();
        var now = DateTimeOffset.UtcNow;
        attendance.ClockIn(now, null, null, null, true, FaceCheck.NotChecked, null);

        attendance.ClockOut(now.AddHours(8), 10.7m, 106.6m, 20, false, FaceCheck.Matched, 0.99);

        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);
    }

    [Fact]
    public void Correction_Approve_RecordsReviewMetadata()
    {
        var reviewer = Guid.NewGuid();
        var reviewedAt = DateTimeOffset.UtcNow;
        var correction = CreateCorrection();

        correction.Approve(reviewer, reviewedAt, "  Hợp lệ  ");

        correction.Status.Should().Be(CorrectionStatus.Approved);
        correction.ReviewedBy.Should().Be(reviewer);
        correction.ReviewedAt.Should().Be(reviewedAt);
        correction.ReviewNote.Should().Be("Hợp lệ");
    }

    [Fact]
    public void Correction_Reject_RecordsReviewMetadata()
    {
        var reviewer = Guid.NewGuid();
        var reviewedAt = DateTimeOffset.UtcNow;
        var correction = CreateCorrection();

        correction.Reject(reviewer, reviewedAt, "  Không đủ bằng chứng  ");

        correction.Status.Should().Be(CorrectionStatus.Rejected);
        correction.ReviewedBy.Should().Be(reviewer);
        correction.ReviewedAt.Should().Be(reviewedAt);
        correction.ReviewNote.Should().Be("Không đủ bằng chứng");
    }

    /// <summary>Creates an empty valid attendance row.</summary>
    /// <returns>A new attendance row.</returns>
    private static Attendance CreateAttendance() =>
        Attendance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);

    /// <summary>Creates a valid pending correction.</summary>
    /// <returns>A pending correction.</returns>
    private static AttendanceCorrection CreateCorrection() =>
        AttendanceCorrection.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            null,
            "Quên chấm công",
            DateTimeOffset.UtcNow);
}
