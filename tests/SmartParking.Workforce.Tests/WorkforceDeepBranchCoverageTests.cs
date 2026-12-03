using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.FaceEnrollment;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Application.Features.Requests;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Features.StaffAttendance;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Tests;

/// <summary>Branch coverage of the Workforce domain and rules (moved from ParkingDeepBranchCoverageTests).</summary>
public class WorkforceDeepBranchCoverageTests
{
    [Fact]
    public void Attendance_DomainBranchScenarios_Covered()
    {
        var shiftAssignmentId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var staffUserId = Guid.NewGuid();

        // 1. Argument validation on Create
        Assert.Throws<ArgumentException>(() =>
            Attendance.Create(Guid.Empty, lotId, staffUserId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            Attendance.Create(shiftAssignmentId, Guid.Empty, staffUserId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            Attendance.Create(shiftAssignmentId, lotId, Guid.Empty, DateTimeOffset.UtcNow));

        var attendance = Attendance.Create(shiftAssignmentId, lotId, staffUserId, DateTimeOffset.UtcNow);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 2. ClockIn AutoApproved: inside geofence and FaceMatched
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 15.0, false, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.AutoApproved);

        // ClockIn PendingReview: outside geofence
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 150.0, true, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // ClockIn PendingReview: face not matched (Mismatch)
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 10.0, false, FaceCheck.Mismatch, 0.4);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 3. ClockOut
        // Inside geofence and matched: doesn't degrade AutoApproved
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 15.0, false, FaceCheck.Matched, 0.95);
        attendance.ClockOut(DateTimeOffset.UtcNow.AddHours(8), 10.5m, 106.5m, 15.0, false, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.AutoApproved);

        // ClockOut outside geofence: degrades to PendingReview
        attendance.ClockOut(DateTimeOffset.UtcNow.AddHours(8), 10.5m, 106.5m, 200.0, true, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 4. Approve
        var reviewerId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => attendance.Approve(Guid.Empty, DateTimeOffset.UtcNow, null));
        Assert.Throws<ArgumentException>(() => attendance.Approve(reviewerId, DateTimeOffset.UtcNow, new string('x', 501)));

        attendance.Approve(reviewerId, DateTimeOffset.UtcNow, "Approved by manager");
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.Approved);

        // 5. SetTimes
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(() => attendance.SetTimes(now.AddHours(5), now, now));
        attendance.SetTimes(now.AddMinutes(-30), now.AddHours(8), now);
        attendance.ClockInAt.Should().NotBeNull();
        attendance.ClockOutAt.Should().NotBeNull();
    }

    [Fact]
    public void AttendanceCorrection_DomainBranchScenarios_Covered()
    {
        var shiftAssignmentId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var staffUserId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // 1. Argument validation on Create
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(Guid.Empty, staffUserId, lotId, now, now.AddHours(4), "Valid reason", now));
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, Guid.Empty, lotId, now, now.AddHours(4), "Valid reason", now));
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, Guid.Empty, now, now.AddHours(4), "Valid reason", now));

        // Neither clockin nor clockout provided
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, null, null, "Valid reason", now));

        // Clockin after clockout
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now.AddHours(5), now, "Valid reason", now));

        // Reason too short or too long
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), "abc", now));
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), new string('x', 501), now));

        // 2. Valid creation and review transitions
        var correction = AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), "Corrected timestamp", now);
        correction.Status.Should().Be(CorrectionStatus.Pending);

        var reviewerId = Guid.NewGuid();
        correction.Approve(reviewerId, now.AddHours(1), "Looks good");
        correction.Status.Should().Be(CorrectionStatus.Approved);

        var correction2 = AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), "Another timestamp", now);
        correction2.Reject(reviewerId, now.AddHours(1), "Rejected invalid attendance proof");
        correction2.Status.Should().Be(CorrectionStatus.Rejected);
    }

    [Fact]
    public void AttendanceChangeLog_DomainBranchScenarios_Covered()
    {
        var shiftAssignmentId = Guid.NewGuid();
        var changerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(Guid.Empty, changerId, now, null, null, now, now.AddHours(4), "Valid reason", AttendanceChangeSource.ManagerEdit));
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(shiftAssignmentId, Guid.Empty, now, null, null, now, now.AddHours(4), "Valid reason", AttendanceChangeSource.ManagerEdit));
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(shiftAssignmentId, changerId, now, null, null, now, now.AddHours(4), "bad", AttendanceChangeSource.ManagerEdit));

        var log = AttendanceChangeLog.Create(shiftAssignmentId, changerId, now, null, null, now, now.AddHours(4), "Valid Reason", AttendanceChangeSource.ManagerEdit);
        log.Reason.Should().Be("Valid Reason");
    }

    [Fact]
    public void AttendancePeriodLock_DomainBranchScenarios_Covered()
    {
        var lotId = Guid.NewGuid();
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 1, 31);
        var user = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(Guid.Empty, from, to, user, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(lotId, from, to, Guid.Empty, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(lotId, to, from, user, DateTimeOffset.UtcNow)); // inverted range (< 1 day)
        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(lotId, from, from.AddDays(70), user, DateTimeOffset.UtcNow)); // > 62 days

        var periodLock = AttendancePeriodLock.Create(lotId, from, to, user, DateTimeOffset.UtcNow);
        periodLock.ParkingLotId.Should().Be(lotId);
        periodLock.FromDate.Should().Be(from);
        periodLock.ToDate.Should().Be(to);
        periodLock.LockedBy.Should().Be(user);
    }

    [Fact]
    public void ShiftAssignment_DomainBranchScenarios_Covered()
    {
        var lotId = Guid.NewGuid();
        var position = LotPosition.Create(lotId, "Pos 1", 1, DateTimeOffset.UtcNow);
        var shift = Shift.Create(lotId, "Morning", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, null, DateTimeOffset.UtcNow);

        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var workDate = new DateOnly(2026, 5, 1);

        // Mismatched lot between position and shift
        var otherLotPosition = LotPosition.Create(Guid.NewGuid(), "Pos Other", 2, DateTimeOffset.UtcNow);
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, staffId, workDate, otherLotPosition, null, managerId, DateTimeOffset.UtcNow));

        // Empty staffId or managerId
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, Guid.Empty, workDate, position, null, managerId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, staffId, workDate, position, null, Guid.Empty, DateTimeOffset.UtcNow));

        // Long note
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, staffId, workDate, position, new string('z', 501), managerId, DateTimeOffset.UtcNow));

        // Valid assignment
        var assignment = ShiftAssignment.Create(shift, staffId, workDate, position, "Normal note", managerId, DateTimeOffset.UtcNow);
        assignment.PositionName.Should().Be("Pos 1");
        assignment.Note.Should().Be("Normal note");
    }

    [Fact]
    public void FaceEnrollment_DomainBranchScenarios_Covered()
    {
        var staffId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() =>
            FaceEnrollment.Create(Guid.Empty, "encrypted-template", "photos", now, now));
        Assert.Throws<ArgumentException>(() =>
            FaceEnrollment.Create(staffId, "", "photos", now, now));

        var enrollment = FaceEnrollment.Create(staffId, "encrypted-template", "photos", now, now);
        enrollment.StaffUserId.Should().Be(staffId);
        enrollment.Status.Should().Be(FaceEnrollmentStatus.PendingApproval);
        enrollment.EncryptedTemplate.Should().Be("encrypted-template");
        enrollment.EncryptedPhotos.Should().Be("photos");

        var reviewerId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => enrollment.Reject(Guid.Empty, now, "Invalid"));
        Assert.Throws<ArgumentException>(() => enrollment.Reject(reviewerId, now, ""));

        enrollment.Approve(reviewerId, now);
        enrollment.Status.Should().Be(FaceEnrollmentStatus.Approved);
        enrollment.EncryptedPhotos.Should().Be("photos");

        var enrollment2 = FaceEnrollment.Create(staffId, "template2", "photos2", now, now);
        enrollment2.Reject(reviewerId, now, "Photo is blurry");
        enrollment2.Status.Should().Be(FaceEnrollmentStatus.Rejected);
        enrollment2.RejectReason.Should().Be("Photo is blurry");
        enrollment2.EncryptedPhotos.Should().BeNull();

        enrollment.Revoke(now);
        enrollment.Status.Should().Be(FaceEnrollmentStatus.Revoked);
        enrollment.EncryptedTemplate.Should().BeNull();
        enrollment.EncryptedPhotos.Should().BeNull();
    }

    [Fact]
    public void ManagerAttendanceRules_AllBranches_Covered()
    {
        var now = DateTimeOffset.UtcNow;
        var d1 = new DateOnly(2026, 5, 1);
        var d2 = new DateOnly(2026, 5, 10);

        // ResolveDateRange
        var r1 = ManagerAttendanceRules.ResolveDateRange(d1, d2, now);
        r1.From.Should().Be(d1);
        r1.To.Should().Be(d2);

        var r2 = ManagerAttendanceRules.ResolveDateRange(d1, null, now);
        r2.From.Should().Be(d1);
        r2.To.Should().Be(d1.AddDays(6));

        var r3 = ManagerAttendanceRules.ResolveDateRange(null, d2, now);
        r3.From.Should().Be(d2.AddDays(-6));
        r3.To.Should().Be(d2);

        var r4 = ManagerAttendanceRules.ResolveDateRange(null, null, now);
        r4.From.DayOfWeek.Should().Be(DayOfWeek.Monday);

        // ValidateEditableTimes
        var shift = Shift.Create(Guid.NewGuid(), "Morning", new TimeOnly(8, 0), new TimeOnly(17, 0), 60, null, now);
        var pos = LotPosition.Create(shift.ParkingLotId, "Gate", 1, now);
        var assignment = ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 5, 1), pos, null, Guid.NewGuid(), now);

        // Neither provided -> throws
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, null, null));

        // clockIn out of bounds
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt.AddHours(-3), null));
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.EndsAt.AddHours(5), null));

        // clockOut out of bounds
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, null, assignment.StartsAt.AddHours(-3)));
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, null, assignment.EndsAt.AddHours(5)));

        // clockIn > clockOut
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt.AddHours(2), assignment.StartsAt.AddHours(1)));

        // valid calls
        ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt, null);
        ManagerAttendanceRules.ValidateEditableTimes(assignment, null, assignment.EndsAt);
        ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt, assignment.EndsAt);
    }

    [Fact]
    public async Task StaffAttendanceSupport_AllBranches_Covered()
    {
        var d1 = new DateOnly(2026, 5, 1);
        var d2 = new DateOnly(2026, 5, 7);

        // ResolveRange
        var r1 = StaffAttendanceSupport.ResolveRange(d1, d2, d1, d2);
        r1.From.Should().Be(d1);
        var r2 = StaffAttendanceSupport.ResolveRange(d1, null, d1, d2);
        r2.To.Should().Be(d1.AddDays(6));
        var r3 = StaffAttendanceSupport.ResolveRange(null, d2, d1, d2);
        r3.From.Should().Be(d2.AddDays(-6));
        var r4 = StaffAttendanceSupport.ResolveRange(null, null, d1, d2);
        r4.From.Should().Be(d1);

        // CalculateGeofence
        var lot = new LotInfo(Guid.NewGuid(), "test-lot", "Test Lot", true, null, 10.762m, 106.660m, null, null);
        var resDisabled = StaffAttendanceSupport.CalculateGeofence(false, lot, 10.762m, 106.660m);
        resDisabled.DistanceMeters.Should().BeNull();
        resDisabled.OutsideGeofence.Should().BeFalse();

        var resNullCoords = StaffAttendanceSupport.CalculateGeofence(true, lot, null, null);
        resNullCoords.OutsideGeofence.Should().BeTrue();

        var resInside = StaffAttendanceSupport.CalculateGeofence(true, lot, 10.762m, 106.660m);
        resInside.OutsideGeofence.Should().BeFalse();

        var resFar = StaffAttendanceSupport.CalculateGeofence(true, lot, 11.0m, 107.0m);
        resFar.OutsideGeofence.Should().BeTrue();

        // VerifyFaceAsync
        var mockVerifier = new Mock<IFaceVerifier>();
        var nullResult = await StaffAttendanceSupport.VerifyFaceAsync(mockVerifier.Object, Guid.NewGuid(), null, null, NullLogger.Instance, CancellationToken.None);
        nullResult.Result.Should().Be(FaceCheck.NotChecked);

        mockVerifier.Setup(v => v.VerifyAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("API Down"));
        var unavailableResult = await StaffAttendanceSupport.VerifyFaceAsync(mockVerifier.Object, Guid.NewGuid(), new[] { "data:image/png;base64,AAAA" }, null, NullLogger.Instance, CancellationToken.None);
        unavailableResult.Result.Should().Be(FaceCheck.Unavailable);
    }

    [Fact]
    public void FaceImageRules_AllBranches_Covered()
    {
        FaceImageRules.IsValidChallenge(null).Should().BeTrue();
        FaceImageRules.IsValidChallenge("turnLeft").Should().BeTrue();
        FaceImageRules.IsValidChallenge("turnRight").Should().BeTrue();
        FaceImageRules.IsValidChallenge("blink").Should().BeFalse();

        FaceImageRules.IsSmallEnough(null).Should().BeFalse();
        FaceImageRules.IsSmallEnough("").Should().BeFalse();
        FaceImageRules.IsSmallEnough("data:image/png;base64,AAAA").Should().BeTrue();
        FaceImageRules.IsSmallEnough("AAAA").Should().BeTrue();
        FaceImageRules.IsSmallEnough(new string('A', 3_000_000)).Should().BeFalse();
    }

    [Fact]
    public void ShiftClock_AllBranches_Covered()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Morning", new TimeOnly(8, 0), new TimeOnly(17, 0), 60, null, DateTimeOffset.UtcNow);
        var pos = LotPosition.Create(shift.ParkingLotId, "Gate", 1, DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 5, 1), pos, null, Guid.NewGuid(), DateTimeOffset.UtcNow);

        // 1. Evaluate with ClockOut -> Finished
        var attFinished = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, DateTimeOffset.UtcNow);
        attFinished.SetTimes(assignment.StartsAt, assignment.EndsAt, DateTimeOffset.UtcNow);
        var evalFinished = ShiftClock.Evaluate(assignment, attFinished, assignment.EndsAt.AddHours(1));
        evalFinished.Phase.Should().Be(AttendancePhase.Finished);

        // 2. Evaluate with ClockIn, missing clockout -> MissingClockOut
        var attClockInOnly = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, DateTimeOffset.UtcNow);
        attClockInOnly.SetTimes(assignment.StartsAt, null, DateTimeOffset.UtcNow);
        var evalMissing = ShiftClock.Evaluate(assignment, attClockInOnly, assignment.EndsAt.AddHours(3));
        evalMissing.Phase.Should().Be(AttendancePhase.MissingClockOut);

        // 3. Evaluate with ClockIn, on duty -> Working
        var evalWorking = ShiftClock.Evaluate(assignment, attClockInOnly, assignment.StartsAt.AddHours(1));
        evalWorking.Phase.Should().Be(AttendancePhase.Working);

        // 4. No ClockIn, before shift -> Upcoming
        var evalUpcoming = ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddHours(-1));
        evalUpcoming.Phase.Should().Be(AttendancePhase.Upcoming);

        // 5. No ClockIn, during shift -> Open
        var evalOpen = ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddHours(1));
        evalOpen.Phase.Should().Be(AttendancePhase.Open);

        // 6. No ClockIn, after shift -> Absent
        var evalAbsent = ShiftClock.Evaluate(assignment, null, assignment.EndsAt.AddHours(1));
        evalAbsent.Phase.Should().Be(AttendancePhase.Absent);

        // 7. Late & Early Leave flags
        var attLateEarly = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, DateTimeOffset.UtcNow);
        attLateEarly.SetTimes(assignment.StartsAt.AddMinutes(20), assignment.EndsAt.AddMinutes(-20), DateTimeOffset.UtcNow);
        var evalLateEarly = ShiftClock.Evaluate(assignment, attLateEarly, assignment.EndsAt);
        evalLateEarly.IsLate.Should().BeTrue();
        evalLateEarly.IsEarlyLeave.Should().BeTrue();
        evalLateEarly.LateMinutes.Should().BeGreaterThan(0);
        evalLateEarly.EarlyLeaveMinutes.Should().BeGreaterThan(0);

        // 8. Overlaps
        ShiftClock.Overlaps(assignment.StartsAt, assignment.EndsAt, assignment.StartsAt.AddHours(1), assignment.EndsAt.AddHours(1)).Should().BeTrue();
        ShiftClock.Overlaps(assignment.StartsAt, assignment.EndsAt, assignment.EndsAt.AddHours(1), assignment.EndsAt.AddHours(2)).Should().BeFalse();

        // 9. NightMinutes
        ShiftClock.NightMinutes(assignment.EndsAt, assignment.StartsAt).Should().Be(0); // to <= from
        ShiftClock.NightMinutes(assignment.StartsAt, assignment.EndsAt).Should().BeGreaterOrEqualTo(0);

        // 10. PaidWorkedMinutes & PaidNightMinutes
        var paidMins = ShiftClock.PaidWorkedMinutes(assignment, assignment.StartsAt, assignment.EndsAt);
        paidMins.Should().BeGreaterThan(0);
        var nightMins = ShiftClock.PaidNightMinutes(assignment, assignment.StartsAt, assignment.EndsAt);
        nightMins.Should().BeGreaterOrEqualTo(0);
        ShiftClock.WorkedMinutes(assignment.StartsAt, assignment.EndsAt, 30).Should().BeGreaterThan(0);
    }

    [Fact]
    public void LotPosition_AttendanceCorrection_AttendanceChangeLog_ExtraBranches()
    {
        var lotId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // LotPosition validation
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, "", 1, now));
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, new string('p', 51), 1, now));
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, "Valid", -1, now));
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, "Valid", 1000, now));

        var pos = LotPosition.Create(lotId, "Pos 1", 1, now);
        pos.Update("Pos Updated", 2);
        pos.Name.Should().Be("Pos Updated");
        pos.Deactivate();
        pos.IsActive.Should().BeFalse();
        pos.Activate();
        pos.IsActive.Should().BeTrue();

        // AttendanceCorrection Review validation
        var corr = AttendanceCorrection.Create(Guid.NewGuid(), Guid.NewGuid(), lotId, now, now.AddHours(4), "Reason 123", now);
        Assert.Throws<ArgumentException>(() => corr.Approve(Guid.Empty, now, "Note"));
        Assert.Throws<ArgumentException>(() => corr.Approve(Guid.NewGuid(), now, new string('n', 501)));

        // AttendanceChangeLog validation & optional timestamp combinations
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(Guid.NewGuid(), Guid.NewGuid(), now, null, null, now.AddHours(5), now, "Valid Reason", AttendanceChangeSource.ManagerEdit));
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(Guid.NewGuid(), Guid.NewGuid(), now, null, null, now, now.AddHours(1), null!, AttendanceChangeSource.ManagerEdit));
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(Guid.NewGuid(), Guid.NewGuid(), now, null, null, now, now.AddHours(1), new string('r', 501), AttendanceChangeSource.ManagerEdit));

        var clearedLog = AttendanceChangeLog.Create(
            Guid.NewGuid(), Guid.NewGuid(), now, now, now.AddHours(8), null, null, "Cleared clocks", AttendanceChangeSource.ManagerEdit);
        clearedLog.OldClockIn.Should().NotBeNull();
        clearedLog.NewClockIn.Should().BeNull();
        clearedLog.NewClockOut.Should().BeNull();

        var partialLog = AttendanceChangeLog.Create(
            Guid.NewGuid(), Guid.NewGuid(), now, null, null, now, null, "Clock in only", AttendanceChangeSource.CorrectionApproved);
        partialLog.NewClockIn.Should().NotBeNull();
        partialLog.NewClockOut.Should().BeNull();
    }

    [Fact]
    public void Shift_Overnight_Update_And_Deactivate()
    {
        var lotId = Guid.NewGuid();
        var overnightShift = Shift.Create(lotId, "Night", new TimeOnly(22, 0), new TimeOnly(6, 0), 0, null, DateTimeOffset.UtcNow);
        overnightShift.IsOvernight.Should().BeTrue();
        overnightShift.Update("Night Updated", new TimeOnly(22, 0), new TimeOnly(6, 0), 30, new TimeOnly(2, 0));
        overnightShift.Name.Should().Be("Night Updated");
        overnightShift.Deactivate();
        overnightShift.IsActive.Should().BeFalse();
    }

    private sealed class TestWorkforceApiController : ApiControllerBase
    {
        /// <summary>Exposes <see cref="ApiControllerBase.GetUserId"/> for unit testing.</summary>
        public Guid CallGetUserId() => GetUserId();
    }

    /// <summary>Covers <see cref="ApiControllerBase.GetUserId"/> claim fallback and invalid-guid error branches.</summary>
    [Fact]
    public void ApiControllerBase_GetUserId_CoversClaimsAndInvalidBranches()
    {
        var userId = Guid.NewGuid();
        var ctrl = new TestWorkforceApiController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())]))
                }
            }
        };
        ctrl.CallGetUserId().Should().Be(userId);

        ctrl.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.Throws<UnauthorizedAccessException>(() => ctrl.CallGetUserId());

        ctrl.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "bad-guid")]));
        Assert.Throws<UnauthorizedAccessException>(() => ctrl.CallGetUserId());
    }

    /// <summary>Covers both random outcomes of <see cref="GetFaceChallengeHandler"/>.</summary>
    [Fact]
    public async Task GetFaceChallengeHandler_ProducesBothTurnLeftAndTurnRight()
    {
        var handler = new GetFaceChallengeHandler();
        var seen = new HashSet<string>();
        for (var i = 0; i < 80 && seen.Count < 2; i++)
        {
            var dto = await handler.Handle(new GetFaceChallengeQuery(Guid.NewGuid()), CancellationToken.None);
            seen.Add(dto.Challenge);
        }

        seen.Should().BeEquivalentTo(["turnLeft", "turnRight"]);
    }

    /// <summary>Covers null JSON deserialization in <see cref="GetLotFaceEnrollmentsHandler"/>.</summary>
    [Fact]
    public async Task GetLotFaceEnrollmentsHandler_WhenPhotosJsonIsNullLiteral_ReturnsEmptyPhotos()
    {
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var enrollment = FaceEnrollment.Create(staffId, "enc-tpl", "enc-photos", now, now);

        var enrollmentsRepo = new Mock<IFaceEnrollmentRepository>();
        enrollmentsRepo.Setup(r => r.GetByStaffIdsAndStatusAsync(It.IsAny<IReadOnlyCollection<Guid>>(), FaceEnrollmentStatus.PendingApproval, It.IsAny<CancellationToken>()))
            .ReturnsAsync([enrollment]);

        var lots = new Mock<IParkingLotGateway>();
        lots.Setup(l => l.GetActiveAssignmentsByLotIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new LotStaffAssignment(Guid.NewGuid(), staffId, lotId, now)]);

        var directory = new Mock<IStaffDirectory>();
        directory.Setup(d => d.GetByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffDirectoryResult(new Dictionary<Guid, StaffBasicInfo>(), true));

        var protector = new Mock<IFaceTemplateProtector>();
        protector.Setup(p => p.Unprotect("enc-photos")).Returns("null");

        var handler = new GetLotFaceEnrollmentsHandler(enrollmentsRepo.Object, lots.Object, directory.Object, protector.Object);
        var result = await handler.Handle(new GetLotFaceEnrollmentsQuery(lotId, FaceEnrollmentStatus.PendingApproval), CancellationToken.None);

        result.Should().ContainSingle();
        result[0].Photos.Should().BeEmpty();
    }

    /// <summary>Covers empty-cell CSV escaping in <see cref="ExportPayrollPeriodHandler"/> and date clamping in <see cref="PayrollRunner"/>.</summary>
    [Fact]
    public async Task PayrollExport_And_PayrollRunner_CoverEmptyCellAndLeaveClampingBranches()
    {
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero);
        var period = PayrollPeriod.Create(lotId, 2026, 11, Guid.NewGuid(), now);
        var rules = PayrollDefaults.RuleSets(now)[1];
        var grade = PayGrade.Create("STAFF-1", "Nhân viên", PayGradeCategory.Staff, 1, 6_000_000, 0);
        var profile = SalaryProfile.Create(staffId, new SalaryTerms(ContractType.FullTime, grade.Id, 0, 0, 0, 0, true, new DateOnly(2026, 1, 1)), Guid.NewGuid(), now);
        typeof(SalaryProfile).GetProperty(nameof(SalaryProfile.PayGrade))!.SetValue(profile, grade);

        // Paid leaves: one spanning outside [FirstDay..LastDay], one strictly inside [FirstDay..LastDay]
        var spanningLeave = LeaveRequest.Create(staffId, lotId, LeaveType.Annual, new DateOnly(2026, 10, 28), new DateOnly(2026, 11, 5), 7m, "Nghỉ phép dài", now);
        spanningLeave.Approve(Guid.NewGuid(), now, null);
        var trailingLeave = LeaveRequest.Create(staffId, lotId, LeaveType.Annual, new DateOnly(2026, 11, 25), new DateOnly(2026, 12, 3), 7m, "Nghỉ cuối tháng", now);
        trailingLeave.Approve(Guid.NewGuid(), now, null);

        var payrollRepo = new Mock<IPayrollRepository>();
        payrollRepo.Setup(r => r.GetRuleSetInForceAsync(period.LastDay, It.IsAny<CancellationToken>())).ReturnsAsync(rules);
        payrollRepo.Setup(r => r.GetLotSettingAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync(LotPayrollSetting.Default(lotId));
        payrollRepo.Setup(r => r.GetHolidaysAsync(period.FirstDay, period.LastDay, lotId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        payrollRepo.Setup(r => r.GetProfilesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync([profile]);
        payrollRepo.Setup(r => r.GetPeriodAsync(period.Id, It.IsAny<CancellationToken>())).ReturnsAsync(period);

        var requestRepo = new Mock<IStaffRequestRepository>();
        requestRepo.Setup(r => r.GetApprovedOvertimeByLotAsync(lotId, period.FirstDay, period.LastDay, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        requestRepo.Setup(r => r.GetApprovedLeaveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), period.FirstDay, period.LastDay, It.IsAny<CancellationToken>()))
            .ReturnsAsync([spanningLeave, trailingLeave]);

        var assignmentRepo = new Mock<IShiftAssignmentRepository>();
        assignmentRepo.Setup(r => r.GetByLotAndDateRangeAsync(lotId, period.FirstDay, period.LastDay, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var attendanceRepo = new Mock<IAttendanceRepository>();
        attendanceRepo.Setup(r => r.GetByAssignmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var lots = new Mock<IParkingLotGateway>();
        lots.Setup(l => l.GetActiveAssignmentsByLotIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new LotStaffAssignment(Guid.NewGuid(), staffId, lotId, now)]);

        var directory = new Mock<IStaffDirectory>();
        directory.Setup(d => d.GetByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffDirectoryResult(new Dictionary<Guid, StaffBasicInfo> { [staffId] = new(staffId, "=FormulaName", null, true, "Staff") }, true));

        var runner = new PayrollRunner(payrollRepo.Object, requestRepo.Object, assignmentRepo.Object, attendanceRepo.Object, lots.Object, directory.Object);
        await runner.RunAsync(period, new Dictionary<Guid, PayrollAdjustment>(), now, CancellationToken.None);
        period.Payslips.Should().ContainSingle();

        // Also export a payslip with an empty string cell to cover Text("") branch
        var emptyCellPeriod = PayrollPeriod.Create(lotId, 2026, 12, Guid.NewGuid(), now);
        var calc = PayrollCalculator.Calculate(rules, 1, new PayrollEmployee(ContractType.FullTime, 6_000_000, 0, 0, 0, 0, 0, true), new PayrollWork(27, 27, 0, 0, 0, 0, []), PayrollAdjustment.None);
        emptyCellPeriod.SetCalculation(rules.Id, 27, [Payslip.Create(emptyCellPeriod.Id, staffId, "=Sum", "", ContractType.FullTime, PayrollAdjustment.None, calc)], [], now);
        payrollRepo.Setup(r => r.GetPeriodAsync(emptyCellPeriod.Id, It.IsAny<CancellationToken>())).ReturnsAsync(emptyCellPeriod);

        var exportHandler = new ExportPayrollPeriodHandler(payrollRepo.Object);
        var exported = await exportHandler.Handle(new ExportPayrollPeriodQuery(emptyCellPeriod.Id, lotId), CancellationToken.None);
        System.Text.Encoding.UTF8.GetString(exported.Content).Should().Contain("\"'=Sum\",\"\"");
    }

    /// <summary>Covers single-sided valid times in <see cref="SubmitCorrectionHandler"/>.</summary>
    [Fact]
    public void SubmitCorrection_ValidateRequestedTimes_WithSingleSideProvided_AllowsValidBounds()
    {
        var now = DateTimeOffset.UtcNow;
        var shift = Shift.Create(Guid.NewGuid(), "Morning", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, now);
        var pos = LotPosition.Create(shift.ParkingLotId, "Gate", 1, now);
        var assignment = ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 11, 10), pos, null, Guid.NewGuid(), now);

        var method = typeof(SubmitCorrectionHandler).GetMethod("ValidateRequestedTimes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        method.Invoke(null, [assignment, assignment.StartsAt, null]);
        method.Invoke(null, [assignment, null, assignment.EndsAt]);
    }

    /// <summary>Covers missing-shift null branch in <see cref="GetMySwapsHandler"/>.</summary>
    [Fact]
    public async Task GetMySwapsHandler_WhenShiftWasDeleted_ReturnsNullShiftView()
    {
        var lotId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var colleagueId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var shift = Shift.Create(lotId, "Ca sáng", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, now);
        var pos = LotPosition.Create(lotId, "Gate", 1, now);
        var offered = ShiftAssignment.Create(shift, requesterId, new DateOnly(2026, 11, 10), pos, null, Guid.NewGuid(), now);
        var swap = ShiftSwapRequest.Create(offered, colleagueId, null, "Đổi ca giúp", now);

        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(r => r.GetSwapsOfStaffAsync(requesterId, It.IsAny<CancellationToken>())).ReturnsAsync([swap]);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(a => a.GetByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var directory = new Mock<IStaffDirectory>();
        directory.Setup(d => d.GetByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffDirectoryResult(new Dictionary<Guid, StaffBasicInfo>(), true));

        var handler = new GetMySwapsHandler(requests.Object, assignments.Object, directory.Object);
        var result = await handler.Handle(new GetMySwapsQuery(requesterId), CancellationToken.None);

        result.Should().ContainSingle();
        result[0].RequesterShift.Should().BeNull();
    }
}
