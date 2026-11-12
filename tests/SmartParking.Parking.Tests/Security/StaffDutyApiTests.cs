using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.Shifts;

namespace SmartParking.Parking.Tests.Security;

/// <summary>
/// M31: taking a staff member off a lot also takes them off the lot's upcoming shifts, and a staff member who is no
/// longer on duty at a lot cannot clock in or out of that lot's shifts.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class StaffDutyApiTests : ParkingApiTestBase
{
    private const string FaceImage = "data:image/jpeg;base64,AQ==";

    public StaffDutyApiTests(ParkingApiFactory factory) : base(factory) { }

    private sealed record Scenario(TestUser Manager, ParkingLotData Lot, TestUser Staff, Shift Shift);

    private async Task<Scenario> StaffOnDutyAsync()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager, $"Bãi ca trực {Tag()}");
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        var assign = await PostAsync<object>($"{ManagerBase}/{lot.Id}/staff", new { staffUserId = staff.UserId }, manager);
        assign.Status.Should().Be(HttpStatusCode.Created, assign.Body);

        var shift = Shift.Create(lot.Id, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            return await db.SaveChangesAsync();
        });
        return new Scenario(manager, lot, staff, shift);
    }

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

    private Task<ApiResult<object>> UnassignAsync(Scenario s) =>
        DeleteAsync<object>($"{ManagerBase}/{s.Lot.Id}/staff/{s.Staff.UserId}", s.Manager);

    private static DateOnly TodayInVietnam() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    [Fact]
    public async Task Unassign_RemovesTheStaffsUpcomingShiftsAtThatLot_AndKeepsTheRest()
    {
        var s = await StaffOnDutyAsync();
        var past = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(-3));
        var upcoming = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(3));
        var later = await AddShiftAsync(s, s.Staff.UserId, TodayInVietnam().AddDays(10));
        var colleague = Guid.NewGuid();
        var colleaguesShift = await AddShiftAsync(s, colleague, TodayInVietnam().AddDays(3));

        var result = await UnassignAsync(s);

        result.Status.Should().Be(HttpStatusCode.NoContent, result.Body);
        var left = await Factory.WithDbAsync(db => db.ShiftAssignments.Where(a => a.ShiftId == s.Shift.Id).Select(a => a.Id).ToListAsync());
        left.Should().BeEquivalentTo([past.Id, colleaguesShift.Id]);
        left.Should().NotContain([upcoming.Id, later.Id]);
    }

    [Fact]
    public async Task ClockIn_AfterBeingTakenOffTheLot_Is403()
    {
        var s = await StaffOnDutyAsync();
        var assignment = await AddShiftAsync(s, s.Staff.UserId, new DateOnly(2026, 11, 4));
        (await UnassignAsync(s)).Status.Should().Be(HttpStatusCode.NoContent);

        Factory.Clock.Set(assignment.StartsAt);
        try
        {
            var result = await PostAsync<object>(
                $"/api/v1/staff/shifts/{assignment.Id}/clock-in",
                new { latitude = 10.772200m, longitude = 106.698800m, faceImages = new[] { FaceImage } },
                s.Staff);

            result.Status.Should().Be(HttpStatusCode.Forbidden, result.Body);
            result.ErrorCode.Should().Be("STAFF_NOT_ON_DUTY");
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
        (await UnassignAsync(s)).Status.Should().Be(HttpStatusCode.NoContent);

        Factory.Clock.Set(assignment.EndsAt);
        try
        {
            var result = await PostAsync<object>(
                $"/api/v1/staff/shifts/{assignment.Id}/clock-out",
                new { latitude = 10.772200m, longitude = 106.698800m, faceImages = new[] { FaceImage } },
                s.Staff);

            result.Status.Should().Be(HttpStatusCode.Forbidden, result.Body);
            result.ErrorCode.Should().Be("STAFF_NOT_ON_DUTY");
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
