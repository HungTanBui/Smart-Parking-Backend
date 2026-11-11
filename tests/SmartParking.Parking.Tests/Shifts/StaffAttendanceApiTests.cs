using System.Net;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Services;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Shifts;

[Collection(ParkingApiCollection.Name)]
public sealed class StaffAttendanceApiTests : ParkingApiTestBase
{
    private const string StaffBase = "/api/v1/staff";
    private const string FaceImage = "data:image/jpeg;base64,AQ==";

    /// <summary>
    /// Initializes the staff attendance API tests.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    public StaffAttendanceApiTests(ParkingApiFactory factory) : base(factory)
    {
    }

    /// <summary>
    /// Verifies trusted location and face evidence auto-approve a clock-in.
    /// </summary>
    [Fact]
    public async Task ClockIn_InsideGeofenceAndMatchedFace_ReturnsAutoApproved()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        try
        {
            var result = await PostAsync<AssignmentData>(
                ClockInUrl(scenario.Assignment.Id),
                TrustedEvidence(),
                scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Attendance!.ReviewStatus.Should().Be("AutoApproved");
            result.Data.Attendance.ClockInFace.Should().Be("Matched");
            result.Data.Attendance.ClockInOutsideGeofence.Should().BeFalse();
            Factory.FaceVerifier.Calls.Should().ContainSingle();
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies coordinates outside the geofence make otherwise trusted evidence pending review.
    /// </summary>
    [Fact]
    public async Task ClockIn_OutsideGeofence_ReturnsPendingReview()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        try
        {
            var result = await PostAsync<AssignmentData>(
                ClockInUrl(scenario.Assignment.Id),
                new { latitude = 10.0m, longitude = 106.0m, faceImages = new[] { FaceImage } },
                scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Attendance!.ReviewStatus.Should().Be("PendingReview");
            result.Data.Attendance.ClockInOutsideGeofence.Should().BeTrue();
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// With the geofence switched off, a far-away (or missing) location does not matter: a matched face auto-approves.
    /// </summary>
    [Fact]
    public async Task ClockIn_GeofenceOff_FarAwayMatchedFace_IsAutoApproved()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        Factory.Attendance = new(GeofenceEnabled: false);
        try
        {
            var result = await PostAsync<AssignmentData>(
                ClockInUrl(scenario.Assignment.Id),
                new { latitude = 10.0m, longitude = 106.0m, faceImages = new[] { FaceImage } },
                scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Attendance!.ReviewStatus.Should().Be("AutoApproved");
            result.Data.Attendance.ClockInOutsideGeofence.Should().BeFalse();
        }
        finally
        {
            Factory.Attendance = new(GeofenceEnabled: true);
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies each untrusted face result makes clock-in pending review.
    /// </summary>
    /// <param name="faceCheck">The fake verifier result.</param>
    [Theory]
    [InlineData(FaceCheck.Mismatch)]
    [InlineData(FaceCheck.LivenessFailed)]
    [InlineData(FaceCheck.NotEnrolled)]
    public async Task ClockIn_UntrustedFace_ReturnsPendingReview(FaceCheck faceCheck)
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        Factory.FaceVerifier.Answer = new FaceVerification(faceCheck, 0.2);
        try
        {
            var result = await PostAsync<AssignmentData>(
                ClockInUrl(scenario.Assignment.Id),
                TrustedEvidence(),
                scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Attendance!.ReviewStatus.Should().Be("PendingReview");
            result.Data.Attendance.ClockInFace.Should().Be(faceCheck.ToString());
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies a verifier exception is recorded as unavailable without failing clock-in.
    /// </summary>
    [Fact]
    public async Task ClockIn_VerifierThrows_StillReturnsOkAndPendingReview()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        Factory.FaceVerifier.Throw = new InvalidOperationException("Vision unavailable");
        try
        {
            var result = await PostAsync<AssignmentData>(
                ClockInUrl(scenario.Assignment.Id),
                TrustedEvidence(),
                scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Attendance!.ClockInFace.Should().Be("Unavailable");
            result.Data.Attendance.ReviewStatus.Should().Be("PendingReview");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies the clock-in window rejects times before opening and at scheduled end.
    /// </summary>
    /// <param name="minutesFromStart">The fake-clock offset from the assignment start.</param>
    [Theory]
    [InlineData(-16)]
    [InlineData(480)]
    public async Task ClockIn_OutsideWindow_ReturnsAttendanceOutsideWindow(int minutesFromStart)
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt.AddMinutes(minutesFromStart));
        try
        {
            var result = await PostAsync<object>(ClockInUrl(scenario.Assignment.Id), TrustedEvidence(), scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_OUTSIDE_WINDOW");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies a second clock-in is rejected.
    /// </summary>
    [Fact]
    public async Task ClockIn_Twice_ReturnsAlreadyClockedIn()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        try
        {
            var first = await PostAsync<AssignmentData>(ClockInUrl(scenario.Assignment.Id), TrustedEvidence(), scenario.Staff);
            first.Status.Should().Be(HttpStatusCode.OK, first.Body);

            var second = await PostAsync<object>(ClockInUrl(scenario.Assignment.Id), TrustedEvidence(), scenario.Staff);
            second.Status.Should().Be(HttpStatusCode.BadRequest, second.Body);
            second.ErrorCode.Should().Be("ATTENDANCE_ALREADY_CLOCKED_IN");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies another staff member cannot discover an assignment through clock-in.
    /// </summary>
    [Fact]
    public async Task ClockIn_SomeoneElsesAssignment_ReturnsNotFound()
    {
        var scenario = await ArrangeAssignmentAsync();
        var otherStaff = NewUser("Staff");
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        try
        {
            var result = await PostAsync<object>(ClockInUrl(scenario.Assignment.Id), TrustedEvidence(), otherStaff);

            result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
            result.ErrorCode.Should().Be("SHIFT_ASSIGNMENT_NOT_FOUND");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies clock-out requires an existing clock-in.
    /// </summary>
    [Fact]
    public async Task ClockOut_WithoutClockIn_ReturnsNotClockedIn()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt.AddHours(1));
        try
        {
            var result = await PostAsync<object>(ClockOutUrl(scenario.Assignment.Id), TrustedEvidence(), scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_NOT_CLOCKED_IN");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies clock-out after the two-hour cutoff is rejected.
    /// </summary>
    [Fact]
    public async Task ClockOut_AfterCutoff_ReturnsOutsideWindow()
    {
        var scenario = await ArrangeAssignmentAsync();
        await InsertClockedInAttendanceAsync(scenario.Assignment);
        Factory.Clock.Set(scenario.Assignment.EndsAt.AddHours(2).AddTicks(1));
        try
        {
            var result = await PostAsync<object>(ClockOutUrl(scenario.Assignment.Id), TrustedEvidence(), scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_OUTSIDE_WINDOW");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies a locked work date rejects attendance mutation.
    /// </summary>
    [Fact]
    public async Task ClockIn_LockedDate_ReturnsAttendancePeriodLocked()
    {
        var scenario = await ArrangeAssignmentAsync();
        await Factory.WithDbAsync(async db =>
        {
            db.AttendancePeriodLocks.Add(AttendancePeriodLock.Create(
                scenario.Lot.Id,
                scenario.Assignment.WorkDate,
                scenario.Assignment.WorkDate,
                Guid.NewGuid(),
                scenario.Assignment.StartsAt));
            await db.SaveChangesAsync();
            return 0;
        });
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        try
        {
            var result = await PostAsync<object>(ClockInUrl(scenario.Assignment.Id), TrustedEvidence(), scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies the five-minute late grace boundary is exclusive.
    /// </summary>
    [Fact]
    public async Task ClockIn_LateGraceBoundary_SetsLateOnlyAfterFiveMinutes()
    {
        var withinGrace = await ArrangeAssignmentAsync(new DateOnly(2026, 11, 4));
        var afterGrace = await ArrangeAssignmentAsync(new DateOnly(2026, 11, 5));
        try
        {
            Factory.Clock.Set(withinGrace.Assignment.StartsAt.AddMinutes(5));
            var first = await PostAsync<AssignmentData>(ClockInUrl(withinGrace.Assignment.Id), TrustedEvidence(), withinGrace.Staff);
            first.Data!.IsLate.Should().BeFalse();

            Factory.Clock.Set(afterGrace.Assignment.StartsAt.AddMinutes(6));
            var second = await PostAsync<AssignmentData>(ClockInUrl(afterGrace.Assignment.Id), TrustedEvidence(), afterGrace.Staff);
            second.Data!.IsLate.Should().BeTrue();
            second.Data.LateMinutes.Should().Be(6);
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies correction creation and duplicate-pending protection.
    /// </summary>
    [Fact]
    public async Task SubmitCorrection_Twice_ReturnsAlreadyPendingOnSecondRequest()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.EndsAt);
        var body = new
        {
            requestedClockIn = scenario.Assignment.StartsAt,
            requestedClockOut = scenario.Assignment.EndsAt,
            reason = "Quên chấm công khi vào ca"
        };
        try
        {
            var first = await PostAsync<CorrectionData>(CorrectionUrl(scenario.Assignment.Id), body, scenario.Staff);
            first.Status.Should().Be(HttpStatusCode.Created, first.Body);
            first.Data!.Status.Should().Be("Pending");

            var second = await PostAsync<object>(CorrectionUrl(scenario.Assignment.Id), body, scenario.Staff);
            second.Status.Should().Be(HttpStatusCode.BadRequest, second.Body);
            second.ErrorCode.Should().Be("CORRECTION_ALREADY_PENDING");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies correction times outside the permitted range are rejected.
    /// </summary>
    [Fact]
    public async Task SubmitCorrection_TimeOutsideRange_ReturnsAttendanceTimeInvalid()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.EndsAt);
        try
        {
            var result = await PostAsync<object>(
                CorrectionUrl(scenario.Assignment.Id),
                new
                {
                    requestedClockIn = scenario.Assignment.StartsAt.AddHours(-2).AddTicks(-1),
                    reason = "Cần sửa thời gian vào ca"
                },
                scenario.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_TIME_INVALID");
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies shift-list and current-shift responses include contract fields and lot name.
    /// </summary>
    [Fact]
    public async Task GetShiftsAndCurrent_ReturnExpectedShapes()
    {
        var scenario = await ArrangeAssignmentAsync();
        Factory.Clock.Set(scenario.Assignment.StartsAt);
        try
        {
            var list = await GetAsync<List<AssignmentData>>(
                $"{StaffBase}/shifts?from={scenario.Assignment.WorkDate:yyyy-MM-dd}&to={scenario.Assignment.WorkDate:yyyy-MM-dd}",
                scenario.Staff);
            list.Status.Should().Be(HttpStatusCode.OK, list.Body);
            list.Data.Should().ContainSingle();
            list.Data![0].LotName.Should().Be(scenario.Lot.Name);
            list.Data[0].Phase.Should().Be("Open");

            var current = await GetAsync<AssignmentData>($"{StaffBase}/shifts/current", scenario.Staff);
            current.Status.Should().Be(HttpStatusCode.OK, current.Body);
            current.Data!.Id.Should().Be(scenario.Assignment.Id);
            current.Data.LotName.Should().Be(scenario.Lot.Name);
        }
        finally
        {
            ResetFakes();
        }
    }

    /// <summary>
    /// Verifies the staff role requirement rejects a manager token.
    /// </summary>
    [Fact]
    public async Task StaffRoute_WithManagerToken_ReturnsForbidden()
    {
        var manager = NewManager();

        var result = await GetAsync<List<AssignmentData>>($"{StaffBase}/shifts", manager);

        result.Status.Should().Be(HttpStatusCode.Forbidden, result.Body);
    }

    /// <summary>
    /// Creates a lot, staff user, shift, and assignment for an API scenario.
    /// </summary>
    /// <param name="workDate">The optional assignment work date.</param>
    /// <returns>The arranged scenario.</returns>
    private async Task<AttendanceScenario> ArrangeAssignmentAsync(DateOnly? workDate = null)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager, $"Bãi ca trực {Tag()}");
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        var shift = Shift.Create(
            lot.Id,
            $"Ca {Tag()}",
            new TimeOnly(8, 0),
            new TimeOnly(16, 0),
            60,
            ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60),
            DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(
            shift,
            staff.UserId,
            workDate ?? new DateOnly(2026, 11, 4),
            ShiftTestData.Position(shift, "Trực quầy"),
            "Quầy vé",
            manager.UserId,
            DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            db.ShiftAssignments.Add(assignment);
            // Clocking needs the staff member on duty at the shift's lot (M31)
            db.StaffAssignments.Add(StaffAssignment.Create(staff.UserId, lot.Id, manager.UserId));
            await db.SaveChangesAsync();
            return 0;
        });
        return new AttendanceScenario(staff, lot, assignment);
    }

    /// <summary>
    /// Inserts trusted clock-in attendance for a clock-out scenario.
    /// </summary>
    /// <param name="assignment">The target assignment.</param>
    /// <returns>A task representing the database operation.</returns>
    private async Task InsertClockedInAttendanceAsync(ShiftAssignment assignment)
    {
        await Factory.WithDbAsync(async db =>
        {
            var attendance = Attendance.Create(
                assignment.Id,
                assignment.ParkingLotId,
                assignment.StaffUserId,
                assignment.StartsAt);
            attendance.ClockIn(
                assignment.StartsAt,
                10.772200m,
                106.698800m,
                0,
                false,
                FaceCheck.Matched,
                0.9);
            db.Attendances.Add(attendance);
            await db.SaveChangesAsync();
            return 0;
        });
    }

    /// <summary>
    /// Creates trusted location and face evidence matching the test-lot entrance.
    /// </summary>
    /// <returns>An anonymous clock request body.</returns>
    private static object TrustedEvidence() => new
    {
        latitude = 10.772200m,
        longitude = 106.698800m,
        faceImages = new[] { FaceImage },
        challenge = "turnLeft"
    };

    /// <summary>
    /// Resets shared fake state changed by an attendance test.
    /// </summary>
    private void ResetFakes()
    {
        Factory.Clock.Reset();
        Factory.FaceVerifier.Reset();
    }

    /// <summary>
    /// Builds a clock-in endpoint URL.
    /// </summary>
    /// <param name="assignmentId">The assignment identifier.</param>
    /// <returns>The clock-in URL.</returns>
    private static string ClockInUrl(Guid assignmentId) => $"{StaffBase}/shifts/{assignmentId}/clock-in";

    /// <summary>
    /// Builds a clock-out endpoint URL.
    /// </summary>
    /// <param name="assignmentId">The assignment identifier.</param>
    /// <returns>The clock-out URL.</returns>
    private static string ClockOutUrl(Guid assignmentId) => $"{StaffBase}/shifts/{assignmentId}/clock-out";

    /// <summary>
    /// Builds a correction endpoint URL.
    /// </summary>
    /// <param name="assignmentId">The assignment identifier.</param>
    /// <returns>The correction URL.</returns>
    private static string CorrectionUrl(Guid assignmentId) => $"{StaffBase}/shifts/{assignmentId}/corrections";

    private sealed record AttendanceScenario(TestUser Staff, ParkingLotData Lot, ShiftAssignment Assignment);

    private sealed class AssignmentData
    {
        public Guid Id { get; init; }
        public string? LotName { get; init; }
        public string? Phase { get; init; }
        public bool IsLate { get; init; }
        public int LateMinutes { get; init; }
        public AttendanceData? Attendance { get; init; }
    }

    private sealed class AttendanceData
    {
        public bool ClockInOutsideGeofence { get; init; }
        public string? ClockInFace { get; init; }
        public string? ReviewStatus { get; init; }
    }

    private sealed class CorrectionData
    {
        public string? Status { get; init; }
    }
}
