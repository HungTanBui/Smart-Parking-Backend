using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Tests.Shifts;

public class ShiftClockTests
{
    private static readonly DateOnly WorkDate = new(2026, 11, 2);

    [Fact]
    public void ToWorkWindow_OvernightShift_ReturnsUtcWindowAcrossMidnight()
    {
        var (startsAt, endsAt) = ShiftClock.ToWorkWindow(WorkDate, new TimeOnly(22, 0), new TimeOnly(6, 0));

        startsAt.Should().Be(new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero));
        endsAt.Should().Be(new DateTimeOffset(2026, 11, 2, 23, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Overlaps_TouchingWindows_ReturnsFalse()
    {
        var start = new DateTimeOffset(2026, 11, 2, 1, 0, 0, TimeSpan.Zero);

        ShiftClock.Overlaps(start, start.AddHours(2), start.AddHours(1), start.AddHours(3)).Should().BeTrue();
        ShiftClock.Overlaps(start, start.AddHours(2), start.AddHours(2), start.AddHours(3)).Should().BeFalse();
    }

    [Fact]
    public void NightMinutes_RangeAcrossMidnight_CountsVietnamNightWindow()
    {
        var from = new DateTimeOffset(2026, 11, 2, 21, 0, 0, ShiftClock.VietnamOffset);
        var to = new DateTimeOffset(2026, 11, 3, 7, 0, 0, ShiftClock.VietnamOffset);

        ShiftClock.NightMinutes(from, to).Should().Be(480);
    }

    [Fact]
    public void WorkedMinutes_SubtractsBreakAndNeverReturnsNegative()
    {
        var clockIn = new DateTimeOffset(2026, 11, 2, 1, 0, 0, TimeSpan.Zero);

        ShiftClock.WorkedMinutes(clockIn, clockIn.AddHours(8), 60).Should().Be(420);
        ShiftClock.WorkedMinutes(clockIn, clockIn.AddMinutes(20), 30).Should().Be(0);
    }

    [Fact]
    public void Evaluate_ProducesEveryAttendancePhase()
    {
        var assignment = CreateAssignment();

        ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddMinutes(-16)).Phase.Should().Be(AttendancePhase.Upcoming);
        ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddMinutes(-15)).Phase.Should().Be(AttendancePhase.Open);
        ShiftClock.Evaluate(assignment, null, assignment.EndsAt).Phase.Should().Be(AttendancePhase.Absent);

        var working = CreateAttendance(assignment);
        working.ClockIn(assignment.StartsAt, 10.7m, 106.6m, 10, false, FaceCheck.Matched, 0.98);
        ShiftClock.Evaluate(assignment, working, assignment.EndsAt.AddHours(1)).Phase.Should().Be(AttendancePhase.Working);
        ShiftClock.Evaluate(assignment, working, assignment.EndsAt.AddHours(2)).Phase.Should().Be(AttendancePhase.MissingClockOut);

        working.ClockOut(assignment.EndsAt, 10.7m, 106.6m, 10, false, FaceCheck.Matched, 0.97);
        ShiftClock.Evaluate(assignment, working, assignment.EndsAt.AddHours(3)).Phase.Should().Be(AttendancePhase.Finished);
    }

    [Fact]
    public void Evaluate_UsesFiveMinuteLateAndEarlyLeaveGrace()
    {
        var assignment = CreateAssignment();
        var withinGrace = CreateAttendance(assignment);
        withinGrace.ClockIn(assignment.StartsAt.AddMinutes(5), null, null, null, true, FaceCheck.NotChecked, null);
        withinGrace.ClockOut(assignment.EndsAt.AddMinutes(-5), null, null, null, true, FaceCheck.NotChecked, null);

        var onBoundary = ShiftClock.Evaluate(assignment, withinGrace, assignment.EndsAt);
        onBoundary.IsLate.Should().BeFalse();
        onBoundary.IsEarlyLeave.Should().BeFalse();

        var outsideGrace = CreateAttendance(assignment);
        outsideGrace.ClockIn(assignment.StartsAt.AddMinutes(6), null, null, null, true, FaceCheck.NotChecked, null);
        outsideGrace.ClockOut(assignment.EndsAt.AddMinutes(-6), null, null, null, true, FaceCheck.NotChecked, null);

        var lateAndEarly = ShiftClock.Evaluate(assignment, outsideGrace, assignment.EndsAt);
        lateAndEarly.IsLate.Should().BeTrue();
        lateAndEarly.LateMinutes.Should().Be(6);
        lateAndEarly.IsEarlyLeave.Should().BeTrue();
        lateAndEarly.EarlyLeaveMinutes.Should().Be(6);
    }

    [Fact]
    public void Evaluate_ClockInWindowOpensExactlyFifteenMinutesEarly()
    {
        var assignment = CreateAssignment();

        ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddMinutes(-15).AddTicks(-1)).Phase
            .Should().Be(AttendancePhase.Upcoming);
        ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddMinutes(-15)).Phase
            .Should().Be(AttendancePhase.Open);
    }

    [Fact]
    public void Evaluate_MissingClockOutStartsExactlyTwoHoursAfterEnd()
    {
        var assignment = CreateAssignment();
        var attendance = CreateAttendance(assignment);
        attendance.ClockIn(assignment.StartsAt, null, null, null, true, FaceCheck.NotChecked, null);

        ShiftClock.Evaluate(assignment, attendance, assignment.EndsAt.AddHours(2).AddTicks(-1)).Phase
            .Should().Be(AttendancePhase.Working);
        ShiftClock.Evaluate(assignment, attendance, assignment.EndsAt.AddHours(2)).Phase
            .Should().Be(AttendancePhase.MissingClockOut);
    }

    /// <summary>Creates a standard daytime assignment for clock tests.</summary>
    /// <returns>A shift assignment from 08:00 to 16:00 Vietnam time.</returns>
    private static ShiftAssignment CreateAssignment()
    {
        var shift = Shift.Create(
            Guid.NewGuid(),
            "Ca ngày",
            new TimeOnly(8, 0),
            new TimeOnly(16, 0),
            60,
            ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60),
            DateTimeOffset.UtcNow);
        return ShiftAssignment.Create(
            shift,
            Guid.NewGuid(),
            WorkDate,
            ShiftTestData.Position(shift, "Trực quầy"),
            null,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow);
    }

    /// <summary>Creates an empty attendance row for an assignment.</summary>
    /// <param name="assignment">The target assignment.</param>
    /// <returns>An empty attendance row.</returns>
    private static Attendance CreateAttendance(ShiftAssignment assignment) =>
        Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, assignment.StartsAt);
}
