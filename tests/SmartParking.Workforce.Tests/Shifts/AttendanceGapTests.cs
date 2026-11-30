using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// Shared arrangement of the attendance gap tests: a manager's lot, a staff member on duty there and one 08:00–16:00
/// shift (60-minute break) on 4 Nov 2026.
/// </summary>
public abstract class AttendanceGapTestBase : WorkforceApiTestBase
{
    /// <summary>A face image the fake verifier accepts.</summary>
    protected const string FaceImage = "data:image/jpeg;base64,AQ==";

    /// <summary>Staff routes.</summary>
    protected const string StaffBase = "/api/v1/staff";

    /// <summary>The work date of the arranged shift.</summary>
    protected static readonly DateOnly WorkDate = new(2026, 11, 4);

    /// <summary>
    /// Creates the test base.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    protected AttendanceGapTestBase(WorkforceApiFactory factory) : base(factory) { }

    /// <summary>The arranged people, lot and shift.</summary>
    /// <param name="Manager">The lot owner.</param>
    /// <param name="LotId">The lot of the shift.</param>
    /// <param name="Staff">The staff member on duty there.</param>
    /// <param name="Assignment">The staff member's shift.</param>
    protected sealed record World(TestUser Manager, Guid LotId, TestUser Staff, ShiftAssignment Assignment);

    /// <summary>
    /// Arranges a manager, a lot, a staff member on duty and their shift.
    /// </summary>
    /// <param name="lotKnownToParking">False for a lot the Parking service no longer knows.</param>
    /// <returns>The arrangement.</returns>
    protected async Task<World> ArrangeAsync(bool lotKnownToParking = true)
    {
        var manager = NewManager();
        var lotId = lotKnownToParking ? (await CreateOkAsync(manager)).Id : Guid.NewGuid();
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        Factory.Lots.PutStaff(staff.UserId, lotId);
        var shift = Shift.Create(lotId, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 60,
            ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, staff.UserId, WorkDate, ShiftTestData.Position(shift), null,
            manager.UserId, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            db.ShiftAssignments.Add(assignment);
            return await db.SaveChangesAsync();
        });
        return new World(manager, lotId, staff, assignment);
    }

    /// <summary>
    /// Saves an attendance row clocked in at the shift start, optionally clocked out at its end.
    /// </summary>
    /// <param name="assignment">The shift.</param>
    /// <param name="clockedOut">Whether the person also clocked out.</param>
    /// <returns>A task that completes when saved.</returns>
    protected Task AddAttendanceAsync(ShiftAssignment assignment, bool clockedOut = false) =>
        Factory.WithDbAsync(async db =>
        {
            var attendance = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, assignment.StartsAt);
            attendance.ClockIn(assignment.StartsAt, 10.7722m, 106.6988m, 0, false, FaceCheck.Matched, 0.9);
            if (clockedOut)
            {
                attendance.ClockOut(assignment.EndsAt, 10.7722m, 106.6988m, 0, false, FaceCheck.Matched, 0.9);
            }

            db.Attendances.Add(attendance);
            return await db.SaveChangesAsync();
        });

    /// <summary>
    /// Locks the attendance of the lot on the shift's work date.
    /// </summary>
    /// <param name="w">The arrangement.</param>
    /// <returns>A task that completes when saved.</returns>
    protected Task LockAsync(World w) =>
        Factory.WithDbAsync(async db =>
        {
            db.AttendancePeriodLocks.Add(AttendancePeriodLock.Create(w.LotId, WorkDate, WorkDate, w.Manager.UserId, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

    /// <summary>
    /// Saves a pending correction of the shift.
    /// </summary>
    /// <param name="assignment">The corrected shift.</param>
    /// <param name="clockIn">Requested clock-in.</param>
    /// <param name="clockOut">Requested clock-out.</param>
    /// <param name="lotId">The lot recorded on the correction; the shift's lot when null.</param>
    /// <returns>The correction.</returns>
    protected async Task<AttendanceCorrection> AddCorrectionAsync(
        ShiftAssignment assignment, DateTimeOffset? clockIn, DateTimeOffset? clockOut, Guid? lotId = null)
    {
        var correction = AttendanceCorrection.Create(assignment.Id, assignment.StaffUserId, lotId ?? assignment.ParkingLotId,
            clockIn, clockOut, "Quên chấm công", DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.AttendanceCorrections.Add(correction);
            return await db.SaveChangesAsync();
        });
        return correction;
    }

    /// <summary>A clock-in/out body that passes the location and face checks.</summary>
    protected static object TrustedEvidence => new
    {
        latitude = 10.772200m,
        longitude = 106.698800m,
        faceImages = new[] { FaceImage },
        challenge = "turnLeft"
    };

    /// <summary>
    /// Runs an action with the clock set, then resets the shared fakes.
    /// </summary>
    /// <param name="at">The time to set.</param>
    /// <param name="action">The action.</param>
    /// <returns>A task that completes when the action is done.</returns>
    protected async Task AtAsync(DateTimeOffset at, Func<Task> action)
    {
        Factory.Clock.Set(at);
        try
        {
            await action();
        }
        finally
        {
            Factory.Clock.Reset();
            Factory.FaceVerifier.Reset();
        }
    }
}

/// <summary>Clock-out and correction paths of the staff API that had no test.</summary>
[Collection(WorkforceApiCollection.Name)]
public class StaffAttendanceGapTests : AttendanceGapTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public StaffAttendanceGapTests(WorkforceApiFactory factory) : base(factory) { }

    private static string ClockOutUrl(ShiftAssignment a) => $"{StaffBase}/shifts/{a.Id}/clock-out";

    private static string CorrectionUrl(ShiftAssignment a) => $"{StaffBase}/shifts/{a.Id}/corrections";

    [Fact]
    public async Task ClockOut_AfterClockingIn_RecordsTheClockOut()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment);

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(ClockOutUrl(w.Assignment), TrustedEvidence, w.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            var saved = await Factory.WithDbAsync(db => db.Attendances.AsNoTracking().SingleAsync(a => a.ShiftAssignmentId == w.Assignment.Id));
            saved.ClockOutAt.Should().Be(w.Assignment.EndsAt);
            saved.ClockOutOutsideGeofence.Should().BeFalse();
            saved.ClockOutFace.Should().Be(FaceCheck.Matched);
        });
    }

    [Fact]
    public async Task ClockOut_Twice_IsAlreadyClockedOut()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment, clockedOut: true);

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(ClockOutUrl(w.Assignment), TrustedEvidence, w.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_ALREADY_CLOCKED_OUT");
        });
    }

    [Fact]
    public async Task ClockOut_InALockedPeriod_IsPeriodLocked()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment);
        await LockAsync(w);

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(ClockOutUrl(w.Assignment), TrustedEvidence, w.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
        });
    }

    [Fact]
    public async Task ClockOut_WhenParkingNoLongerKnowsTheLot_Is404()
    {
        var w = await ArrangeAsync(lotKnownToParking: false);
        await AddAttendanceAsync(w.Assignment);

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(ClockOutUrl(w.Assignment), TrustedEvidence, w.Staff);

            result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
            result.ErrorCode.Should().Be("SHIFT_ASSIGNMENT_NOT_FOUND");
        });
    }

    [Fact]
    public async Task ClockOut_SomeoneElsesShift_Is404()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment);
        var colleague = NewUser("Staff");

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(ClockOutUrl(w.Assignment), TrustedEvidence, colleague);

            result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        });
    }

    [Fact]
    public async Task SubmitCorrection_BeforeTheShiftOpens_IsOutsideWindow()
    {
        var w = await ArrangeAsync();

        await AtAsync(w.Assignment.StartsAt.AddDays(-1), async () =>
        {
            var result = await PostAsync<object>(CorrectionUrl(w.Assignment),
                new { requestedClockIn = w.Assignment.StartsAt, reason = "Quên chấm công" }, w.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_OUTSIDE_WINDOW");
        });
    }

    [Fact]
    public async Task SubmitCorrection_InALockedPeriod_IsPeriodLocked()
    {
        var w = await ArrangeAsync();
        await LockAsync(w);

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(CorrectionUrl(w.Assignment),
                new { requestedClockIn = w.Assignment.StartsAt, reason = "Quên chấm công" }, w.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
        });
    }

    [Fact]
    public async Task SubmitCorrection_SomeoneElsesShift_Is404()
    {
        var w = await ArrangeAsync();

        await AtAsync(w.Assignment.EndsAt, async () =>
        {
            var result = await PostAsync<object>(CorrectionUrl(w.Assignment),
                new { requestedClockIn = w.Assignment.StartsAt, reason = "Quên chấm công" }, NewUser("Staff"));

            result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        });
    }

    [Theory]
    [InlineData(null, 5)] // clock-out more than 4 h after the end
    [InlineData(null, -11)] // clock-out more than 2 h before the start (8 h shift)
    [InlineData(-11, null)] // clock-in more than 2 h before the start (8 h shift)
    [InlineData(5, null)] // clock-in more than 4 h after the end
    [InlineData(2, 1)] // clock-in after clock-out
    public async Task SubmitCorrection_WithImpossibleTimes_IsTimeInvalid(int? clockInHoursAfterEnd, int? clockOutHoursAfterEnd)
    {
        var w = await ArrangeAsync();
        var a = w.Assignment;
        DateTimeOffset? clockOut = clockOutHoursAfterEnd is { } o ? a.EndsAt.AddHours(o) : null;
        DateTimeOffset? clockIn = clockInHoursAfterEnd is { } h ? a.EndsAt.AddHours(h) : null;

        await AtAsync(a.EndsAt, async () =>
        {
            var result = await PostAsync<object>(CorrectionUrl(a),
                new { requestedClockIn = clockIn, requestedClockOut = clockOut, reason = "Sửa giờ ra" }, w.Staff);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("ATTENDANCE_TIME_INVALID");
        });
    }
}

/// <summary>Guard and fallback paths of the manager attendance API that had no test.</summary>
[Collection(WorkforceApiCollection.Name)]
public class ManagerAttendanceGapTests : AttendanceGapTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public ManagerAttendanceGapTests(WorkforceApiFactory factory) : base(factory) { }

    private static string Url(World w, string suffix) => $"{ManagerBase}/{w.LotId}/attendance{suffix}";

    // ---- Approve a correction ----

    [Fact]
    public async Task ApproveCorrection_OfAnotherLot_Is404()
    {
        var w = await ArrangeAsync();
        var other = await ArrangeAsync();
        var correction = await AddCorrectionAsync(other.Assignment, other.Assignment.StartsAt, null);

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/approve"), new { }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        result.ErrorCode.Should().Be("CORRECTION_NOT_FOUND");
    }

    [Fact]
    public async Task ApproveCorrection_WhoseShiftIsAtAnotherLot_Is404()
    {
        var w = await ArrangeAsync();
        var other = await ArrangeAsync();
        // Inconsistent data: the correction says this lot but points at a shift of another lot
        var correction = await AddCorrectionAsync(other.Assignment, other.Assignment.StartsAt, null, lotId: w.LotId);

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/approve"), new { }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        result.ErrorCode.Should().Be("SHIFT_ASSIGNMENT_NOT_FOUND");
    }

    [Fact]
    public async Task ApproveCorrection_InALockedPeriod_IsPeriodLocked()
    {
        var w = await ArrangeAsync();
        var correction = await AddCorrectionAsync(w.Assignment, w.Assignment.StartsAt, null);
        await LockAsync(w);

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/approve"), new { }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
    }

    [Fact]
    public async Task ApproveCorrection_OfOnlyTheClockOut_KeepsTheClockIn_AndUsesTheReasonAsNote()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment);
        var correction = await AddCorrectionAsync(w.Assignment, null, w.Assignment.EndsAt.AddMinutes(-30));

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/approve"), new { }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var saved = await Factory.WithDbAsync(db => db.Attendances.AsNoTracking().SingleAsync(a => a.ShiftAssignmentId == w.Assignment.Id));
        saved.ClockInAt.Should().Be(w.Assignment.StartsAt);
        saved.ClockOutAt.Should().Be(w.Assignment.EndsAt.AddMinutes(-30));
        saved.ReviewNote.Should().Be("Quên chấm công");
    }

    // ---- Reject a correction ----

    [Fact]
    public async Task RejectCorrection_WithATooLongNote_Is400()
    {
        var w = await ArrangeAsync();
        var correction = await AddCorrectionAsync(w.Assignment, w.Assignment.StartsAt, null);

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/reject"), new { note = new string('x', 501) }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task RejectCorrection_OfAnotherLot_Is404()
    {
        var w = await ArrangeAsync();
        var other = await ArrangeAsync();
        var correction = await AddCorrectionAsync(other.Assignment, other.Assignment.StartsAt, null);

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/reject"), new { note = "Không hợp lệ" }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
    }

    [Fact]
    public async Task RejectCorrection_InALockedPeriod_IsPeriodLocked()
    {
        var w = await ArrangeAsync();
        var correction = await AddCorrectionAsync(w.Assignment, w.Assignment.StartsAt, null);
        await LockAsync(w);

        var result = await PostAsync<object>(Url(w, $"/corrections/{correction.Id}/reject"), new { note = "Không hợp lệ" }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
    }

    [Fact]
    public async Task RejectCorrection_OfSomeoneIdentityDoesNotKnow_HasNoName()
    {
        var w = await ArrangeAsync();
        var stranger = Guid.NewGuid();
        var correction = AttendanceCorrection.Create(w.Assignment.Id, stranger, w.LotId, w.Assignment.StartsAt, null,
            "Quên chấm công", DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.AttendanceCorrections.Add(correction);
            return await db.SaveChangesAsync();
        });

        var result = await PostAsync<CorrectionRow>(Url(w, $"/corrections/{correction.Id}/reject"), new { note = "Không hợp lệ" }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Status.Should().Be("Rejected");
        result.Data.StaffName.Should().BeNull();
    }

    // ---- Edit attendance ----

    [Fact]
    public async Task EditAttendance_WithATooLongReason_Is400()
    {
        var w = await ArrangeAsync();

        var result = await PatchAsync<object>(Url(w, $"/{w.Assignment.Id}"),
            new { clockInAt = w.Assignment.StartsAt, reason = new string('x', 501) }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task EditAttendance_OfAnotherLotsShift_Is404()
    {
        var w = await ArrangeAsync();
        var other = await ArrangeAsync();

        var result = await PatchAsync<object>(Url(w, $"/{other.Assignment.Id}"),
            new { clockInAt = other.Assignment.StartsAt, reason = "Sửa giờ vào" }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
    }

    [Fact]
    public async Task EditAttendance_WithNoTimeAtAll_IsTimeInvalid()
    {
        var w = await ArrangeAsync();

        var result = await PatchAsync<object>(Url(w, $"/{w.Assignment.Id}"), new { reason = "Không có giờ nào" }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be("ATTENDANCE_TIME_INVALID");
    }

    [Fact]
    public async Task EditAttendance_OfOnlyTheClockOut_KeepsTheClockIn()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment);

        var result = await PatchAsync<object>(Url(w, $"/{w.Assignment.Id}"),
            new { clockOutAt = w.Assignment.EndsAt.AddMinutes(-15), reason = "Sửa giờ ra" }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var saved = await Factory.WithDbAsync(db => db.Attendances.AsNoTracking().SingleAsync(a => a.ShiftAssignmentId == w.Assignment.Id));
        saved.ClockInAt.Should().Be(w.Assignment.StartsAt);
        saved.ClockOutAt.Should().Be(w.Assignment.EndsAt.AddMinutes(-15));
    }

    // ---- Batch approve, history, corrections list ----

    [Fact]
    public async Task ApproveAttendances_SkipsDuplicatesUnknownAndRowsWithoutAttendance()
    {
        var w = await ArrangeAsync();
        await AddAttendanceAsync(w.Assignment, clockedOut: true);
        var noAttendance = await ArrangeAsync();

        var result = await PostAsync<ApproveResult>(Url(w, "/approve"),
            new { assignmentIds = new[] { w.Assignment.Id, w.Assignment.Id, Guid.NewGuid(), noAttendance.Assignment.Id } },
            w.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Approved.Should().Be(1);
        result.Data.Skipped.Should().Be(3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task ApproveAttendances_WithAnEmptyOrTooLargeBatch_Is400(int count)
    {
        var w = await ArrangeAsync();

        var result = await PostAsync<object>(Url(w, "/approve"),
            new { assignmentIds = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray() }, w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task History_OfAnotherLotsShift_Is404()
    {
        var w = await ArrangeAsync();
        var other = await ArrangeAsync();

        var result = await GetAsync<object>(Url(w, $"/{other.Assignment.Id}/history"), w.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
    }

    [Fact]
    public async Task Corrections_WithAnUnknownStatus_Is400()
    {
        var w = await ArrangeAsync();

        var result = await GetAsync<object>(Url(w, "/corrections?status=whatever"), w.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task Corrections_OfALotWithNone_IsEmpty()
    {
        var w = await ArrangeAsync();

        var result = await GetAsync<PagedData<CorrectionRow>>(Url(w, "/corrections?status=Approved"), w.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Corrections_ShowTheStaffName_OrNoneWhenIdentityDoesNotKnowThePerson()
    {
        var w = await ArrangeAsync();
        await AddCorrectionAsync(w.Assignment, w.Assignment.StartsAt, null);
        var stranger = Guid.NewGuid();
        await Factory.WithDbAsync(async db =>
        {
            // One pending correction per shift: the stranger's is on their own shift of the same lot
            var shift = await db.Shifts.SingleAsync(x => x.Id == w.Assignment.ShiftId);
            var theirs = ShiftAssignment.Create(shift, stranger, WorkDate.AddDays(1), ShiftTestData.Position(shift), null,
                w.Manager.UserId, DateTimeOffset.UtcNow);
            db.ShiftAssignments.Add(theirs);
            db.AttendanceCorrections.Add(AttendanceCorrection.Create(theirs.Id, stranger, w.LotId, null,
                theirs.EndsAt, "Quên giờ ra", DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        var result = await GetAsync<PagedData<CorrectionRow>>(Url(w, "/corrections"), w.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Items.Single(x => x.StaffUserId == w.Staff.UserId).StaffName.Should().NotBeNullOrEmpty();
        result.Data.Items.Single(x => x.StaffUserId == stranger).StaffName.Should().BeNull();
    }

    private sealed record CorrectionRow(Guid Id, Guid StaffUserId, string? StaffName, string Status);

    private sealed record ApproveResult(int Approved, int Skipped);
}
