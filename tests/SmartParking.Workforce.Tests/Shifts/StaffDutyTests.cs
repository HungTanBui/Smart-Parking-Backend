using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// M31 on the Workforce side: when Parking takes a staff member off a lot, their unstarted shifts there are removed
/// (<see cref="ReleaseStaffFromLotCommand"/>), and someone no longer on duty at a lot cannot clock in or out there.
/// (Moved from Parking's StaffDutyApiTests when shifts moved to this service.)
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class StaffDutyTests : WorkforceApiTestBase
{
    private const string FaceImage = "data:image/jpeg;base64,AQ==";

    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public StaffDutyTests(WorkforceApiFactory factory) : base(factory) { }

    private sealed record Scenario(TestUser Manager, ParkingLotData Lot, TestUser Staff, Shift Shift);

    /// <summary>
    /// A manager's lot with one shift template and a staff member on duty there.
    /// </summary>
    /// <returns>The scenario.</returns>
    private async Task<Scenario> StaffOnDutyAsync()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewUser("Staff");
        await PutStaffOnLotAsync(staff.UserId, lot.Id, manager.UserId);

        var shift = Shift.Create(lot.Id, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            return await db.SaveChangesAsync();
        });
        return new Scenario(manager, lot, staff, shift);
    }

    /// <summary>
    /// Saves a shift assignment of the scenario's shift.
    /// </summary>
    /// <param name="s">The scenario.</param>
    /// <param name="staffUserId">Who works the shift.</param>
    /// <param name="workDate">The day.</param>
    /// <returns>The saved assignment.</returns>
    private async Task<ShiftAssignment> AddShiftAsync(Scenario s, Guid staffUserId, DateOnly workDate)
    {
        var assignment = ShiftAssignment.Create(
            s.Shift, staffUserId, workDate, ShiftTestData.Position(s.Shift), null, s.Manager.UserId, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.ShiftAssignments.Add(assignment);
            return await db.SaveChangesAsync();
        });
        return assignment;
    }

    /// <summary>
    /// Sends the release command the way the gRPC endpoint does.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <returns>How many shifts were removed.</returns>
    private async Task<int> ReleaseAsync(Guid staffUserId, Guid lotId)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReleaseStaffFromLotCommand(staffUserId, lotId));
    }

    private static DateOnly TodayInVietnam() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    [Fact]
    public async Task Release_RemovesUpcomingShiftsAtThatLot_KeepsPastColleaguesAndClockedIn()
    {
        var s = await StaffOnDutyAsync();
        var past = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(-3));
        var upcoming = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(3));
        var later = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(10));
        var clockedIn = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(5));
        var colleaguesShift = await AddShiftAsync(s, Guid.NewGuid(), TodayInVietnam().AddDays(3));
        await Factory.WithDbAsync(async db =>
        {
            // Clocked in early: the shift is kept with its attendance
            var attendance = Attendance.Create(clockedIn.Id, clockedIn.ParkingLotId, clockedIn.StaffUserId, DateTimeOffset.UtcNow);
            attendance.ClockIn(clockedIn.StartsAt.AddMinutes(-10), 10.7722m, 106.6988m, 0, false, FaceCheck.Matched, 0.9);
            db.Attendances.Add(attendance);
            return await db.SaveChangesAsync();
        });

        var removed = await ReleaseAsync(s.Staff.UserId, s.Lot.Id);

        removed.Should().Be(2);
        var left = await Factory.WithDbAsync(db => db.ShiftAssignments.Where(a => a.ShiftId == s.Shift.Id).Select(a => a.Id).ToListAsync());
        left.Should().BeEquivalentTo([past.Id, clockedIn.Id, colleaguesShift.Id]);
        left.Should().NotContain([upcoming.Id, later.Id]);
    }

    [Fact]
    public async Task Release_KeepsTheStaffsShiftsAtAnotherLot()
    {
        var s = await StaffOnDutyAsync();
        var upcoming = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(3));

        var removed = await ReleaseAsync(s.Staff.UserId, Guid.NewGuid());

        removed.Should().Be(0);
        (await Factory.WithDbAsync(db => db.ShiftAssignments.AnyAsync(a => a.Id == upcoming.Id))).Should().BeTrue();
    }

    [Fact]
    public async Task Release_WithNoShiftsAtAll_RemovesNothing()
    {
        (await ReleaseAsync(Guid.NewGuid(), Guid.NewGuid())).Should().Be(0);
    }

    [Fact]
    public async Task ClockIn_AfterBeingTakenOffTheLot_Is403()
    {
        var s = await StaffOnDutyAsync();
        var assignment = await AddShiftAsync(s, s.Staff.UserId, new DateOnly(2026, 11, 4));
        Factory.Lots.RemoveStaff(s.Staff.UserId);

        Factory.Clock.Set(assignment.StartsAt);
        try
        {
            var result = await PostAsync<object>(
                $"/api/v1/staff/shifts/{assignment.Id}/clock-in",
                new { latitude = 10.772200m, longitude = 106.698800m, faceImages = new[] { FaceImage } },
                s.Staff);

            result.Status.Should().Be(HttpStatusCode.Forbidden, result.Body);
            result.ErrorCode.Should().Be(ShiftMessages.StaffNotOnDutyCode);
            (await Factory.WithDbAsync(db => db.Attendances.AnyAsync(a => a.ShiftAssignmentId == assignment.Id))).Should().BeFalse();
        }
        finally
        {
            Factory.Clock.Reset();
            Factory.FaceVerifier.Reset();
        }
    }

    [Fact]
    public async Task ClockOut_AfterBeingTakenOffTheLot_Is403()
    {
        var s = await StaffOnDutyAsync();
        var assignment = await AddShiftAsync(s, s.Staff.UserId, new DateOnly(2026, 11, 4));
        await Factory.WithDbAsync(async db =>
        {
            var attendance = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, assignment.StartsAt);
            attendance.ClockIn(assignment.StartsAt, 10.772200m, 106.698800m, 0, false, FaceCheck.Matched, 0.9);
            db.Attendances.Add(attendance);
            return await db.SaveChangesAsync();
        });
        Factory.Lots.RemoveStaff(s.Staff.UserId);

        Factory.Clock.Set(assignment.EndsAt);
        try
        {
            var result = await PostAsync<object>(
                $"/api/v1/staff/shifts/{assignment.Id}/clock-out",
                new { latitude = 10.772200m, longitude = 106.698800m, faceImages = new[] { FaceImage } },
                s.Staff);

            result.Status.Should().Be(HttpStatusCode.Forbidden, result.Body);
            result.ErrorCode.Should().Be(ShiftMessages.StaffNotOnDutyCode);
            (await Factory.WithDbAsync(db => db.Attendances.Where(a => a.ShiftAssignmentId == assignment.Id)
                .Select(a => a.ClockOutAt).SingleAsync())).Should().BeNull();
        }
        finally
        {
            Factory.Clock.Reset();
            Factory.FaceVerifier.Reset();
        }
    }
}
