using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// Guard paths of the manager shift, position and schedule API that had no test: another lot's shift or position,
/// taken names, bad times, inactive positions, dates already over, and the schedule's staff ordering.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class ShiftManagementGapTests : WorkforceApiTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public ShiftManagementGapTests(WorkforceApiFactory factory) : base(factory) { }

    /// <summary>The arranged lot.</summary>
    /// <param name="Manager">The lot owner.</param>
    /// <param name="LotId">The lot.</param>
    /// <param name="StaffId">A staff member on duty there.</param>
    /// <param name="Shift">An active 08:00–16:00 shift template of the lot.</param>
    /// <param name="PositionId">An active position of the lot.</param>
    private sealed record Lot(TestUser Manager, Guid LotId, Guid StaffId, Shift Shift, Guid PositionId);

    /// <summary>
    /// A manager's lot with one staff member, one shift template and one position.
    /// </summary>
    /// <returns>The arrangement.</returns>
    private async Task<Lot> ArrangeAsync()
    {
        var manager = NewManager();
        var lotId = (await CreateOkAsync(manager)).Id;
        var staffId = Guid.NewGuid();
        Factory.StaffDirectory.Add(staffId, $"Nhân viên {Tag()}");
        Factory.Lots.PutStaff(staffId, lotId);
        var shift = Shift.Create(lotId, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
        var positionId = await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            await db.SaveChangesAsync();
            return await ShiftTestData.EnsurePositionIdAsync(db, lotId);
        });
        return new Lot(manager, lotId, staffId, shift, positionId);
    }

    private static string Url(Lot l, string suffix) => $"{ManagerBase}/{l.LotId}/{suffix}";

    private static object Assign(Lot l, Guid? shiftId = null, Guid? positionId = null, params string[] dates) => new
    {
        shiftId = shiftId ?? l.Shift.Id,
        staffUserId = l.StaffId,
        positionId = positionId ?? l.PositionId,
        dates = dates.Length == 0 ? ["2027-01-05"] : dates
    };

    // ---- Assign shifts ----

    [Fact]
    public async Task Assign_WithNoDatesTooManyOrRepeatedDates_Is400()
    {
        var l = await ArrangeAsync();
        var tooMany = Enumerable.Range(1, 32).Select(d => new DateOnly(2027, 1, 1).AddDays(d).ToString("yyyy-MM-dd")).ToArray();

        foreach (var dates in new[] { Array.Empty<string>(), tooMany, ["2027-01-05", "2027-01-05"] })
        {
            var body = new { shiftId = l.Shift.Id, staffUserId = l.StaffId, positionId = l.PositionId, dates };

            var result = await PostAsync<object>(Url(l, "schedule"), body, l.Manager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        }
    }

    [Fact]
    public async Task Assign_AnotherLotsShift_Is404()
    {
        var l = await ArrangeAsync();
        var other = await ArrangeAsync();

        var result = await PostAsync<object>(Url(l, "schedule"), Assign(l, shiftId: other.Shift.Id), l.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        result.ErrorCode.Should().Be(ShiftMessages.ShiftNotFoundCode);
    }

    [Fact]
    public async Task Assign_AnotherLotsPosition_Is404()
    {
        var l = await ArrangeAsync();
        var other = await ArrangeAsync();

        var result = await PostAsync<object>(Url(l, "schedule"), Assign(l, positionId: other.PositionId), l.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        result.ErrorCode.Should().Be(ShiftMessages.PositionNotFoundCode);
    }

    [Fact]
    public async Task Assign_ToAnInactivePosition_Is400()
    {
        var l = await ArrangeAsync();
        await Factory.WithDbAsync(db => db.LotPositions.Where(x => x.Id == l.PositionId)
            .ExecuteUpdateAsync(x => x.SetProperty(p => p.IsActive, false)));

        var result = await PostAsync<object>(Url(l, "schedule"), Assign(l), l.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be(ShiftMessages.PositionInactiveCode);
    }

    [Fact]
    public async Task Assign_TodayAfterTheShiftEnded_IsADateInThePast()
    {
        var l = await ArrangeAsync();
        // 19:00 in Vietnam on 20 Nov 2026: today's 08:00–16:00 shift is already over
        Factory.Clock.Set(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var result = await PostAsync<object>(Url(l, "schedule"), Assign(l, dates: "2026-11-20"), l.Manager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be(ShiftMessages.ShiftDateInPastCode);
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task RemoveAssignment_OfAnotherLot_Is404()
    {
        var l = await ArrangeAsync();
        var other = await ArrangeAsync();
        var assignment = ShiftAssignment.Create(other.Shift, other.StaffId, new DateOnly(2027, 1, 5),
            ShiftTestData.Position(other.Shift), null, other.Manager.UserId, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Attach(other.Shift);
            db.ShiftAssignments.Add(assignment);
            return await db.SaveChangesAsync();
        });

        var result = await DeleteAsync<object>(Url(l, $"schedule/{assignment.Id}"), l.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        (await Factory.WithDbAsync(db => db.ShiftAssignments.AnyAsync(x => x.Id == assignment.Id))).Should().BeTrue();
    }

    /// <summary>
    /// Verifies that deleting an unstarted assignment that has an attendance correction returns HTTP 400
    /// with <see cref="ShiftMessages.ShiftAssignmentHasCorrectionCode"/> and preserves the assignment.
    /// </summary>
    /// <returns>The asynchronous test task.</returns>
    [Fact]
    public async Task RemoveAssignment_WithAttendanceCorrection_Is400()
    {
        var l = await ArrangeAsync();
        var assignResponse = await PostAsync<object>(Url(l, "schedule"), Assign(l), l.Manager);
        assignResponse.Status.Should().Be(HttpStatusCode.Created, assignResponse.Body);

        var assignmentId = await Factory.WithDbAsync(async db =>
        {
            var assignment = await db.ShiftAssignments.SingleAsync(x => x.ParkingLotId == l.LotId && x.StaffUserId == l.StaffId);
            var correction = AttendanceCorrection.Create(
                assignment.Id,
                l.StaffId,
                l.LotId,
                assignment.StartsAt.AddMinutes(5),
                null,
                "Quên chấm công vào ca",
                DateTimeOffset.UtcNow);
            db.AttendanceCorrections.Add(correction);
            await db.SaveChangesAsync();
            return assignment.Id;
        });

        var result = await DeleteAsync<object>(Url(l, $"schedule/{assignmentId}"), l.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentHasCorrectionCode);
        (await Factory.WithDbAsync(db => db.ShiftAssignments.AnyAsync(x => x.Id == assignmentId))).Should().BeTrue();
    }

    // ---- Shift templates ----

    [Fact]
    public async Task UpdateOrDeactivate_AnotherLotsShift_Is404()
    {
        var l = await ArrangeAsync();
        var other = await ArrangeAsync();

        var update = await PutAsync<object>(Url(l, $"shifts/{other.Shift.Id}"),
            new { name = "Ca mới", startTime = "08:00", endTime = "16:00", breakMinutes = 0 }, l.Manager);
        var deactivate = await DeleteAsync<object>(Url(l, $"shifts/{other.Shift.Id}"), l.Manager);

        update.Status.Should().Be(HttpStatusCode.NotFound, update.Body);
        deactivate.Status.Should().Be(HttpStatusCode.NotFound, deactivate.Body);
    }

    [Fact]
    public async Task UpdateShift_ToANameAlreadyUsed_Is400Conflict()
    {
        var l = await ArrangeAsync();
        var taken = Shift.Create(l.LotId, $"Ca tối {Tag()}", new TimeOnly(16, 0), new TimeOnly(22, 0), 0, null, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(taken);
            return await db.SaveChangesAsync();
        });

        var result = await PutAsync<object>(Url(l, $"shifts/{l.Shift.Id}"),
            new { name = taken.Name, startTime = "08:00", endTime = "16:00", breakMinutes = 0 }, l.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be(ShiftMessages.ShiftNameTakenCode);
    }

    [Fact]
    public async Task UpdateShift_WithATimeThatIsNotATime_Is400()
    {
        var l = await ArrangeAsync();

        var result = await PutAsync<object>(Url(l, $"shifts/{l.Shift.Id}"),
            new { name = l.Shift.Name, startTime = "25:00", endTime = "16:00", breakMinutes = 0 }, l.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    // ---- Positions ----

    [Fact]
    public async Task UpdateOrDeactivate_AnotherLotsPosition_Is404()
    {
        var l = await ArrangeAsync();
        var other = await ArrangeAsync();

        var update = await PutAsync<object>(Url(l, $"positions/{other.PositionId}"), new { name = "Cổng phụ", sortOrder = 5, isActive = true }, l.Manager);
        var deactivate = await DeleteAsync<object>(Url(l, $"positions/{other.PositionId}"), l.Manager);

        update.Status.Should().Be(HttpStatusCode.NotFound, update.Body);
        deactivate.Status.Should().Be(HttpStatusCode.NotFound, deactivate.Body);
    }

    [Fact]
    public async Task UpdatePosition_ToANameAlreadyUsed_Is400Conflict()
    {
        var l = await ArrangeAsync();
        await Factory.WithDbAsync(db => ShiftTestData.EnsurePositionIdAsync(db, l.LotId, "Cổng ra"));

        var result = await PutAsync<object>(Url(l, $"positions/{l.PositionId}"), new { name = "Cổng ra", sortOrder = 5, isActive = true }, l.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be(ShiftMessages.PositionNameTakenCode);
    }

    [Fact]
    public async Task UpdatePosition_WithIsActiveFalse_DeactivatesIt()
    {
        var l = await ArrangeAsync();

        var result = await PutAsync<PositionRow>(Url(l, $"positions/{l.PositionId}"), new { name = "Cổng vào", sortOrder = 7, isActive = false }, l.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.IsActive.Should().BeFalse();
        result.Data.SortOrder.Should().Be(7);
    }

    // ---- Schedule ----

    [Theory]
    [InlineData("2027-01-10", "2027-01-05")] // to before from
    [InlineData("2027-01-01", "2027-02-01")] // more than 31 days
    public async Task Schedule_WithABadRange_Is400(string from, string to)
    {
        var l = await ArrangeAsync();

        var result = await GetAsync<object>(Url(l, $"schedule?from={from}&to={to}"), l.Manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task Schedule_ListsNamedStaffFirst_ThenThoseIdentityDoesNotKnow()
    {
        var l = await ArrangeAsync();
        var unknown = Guid.NewGuid();
        Factory.Lots.PutStaff(unknown, l.LotId);

        var result = await GetAsync<ScheduleRow>(Url(l, "schedule?from=2027-01-04&to=2027-01-10"), l.Manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Staff.Select(x => x.StaffUserId).Should().Equal(l.StaffId, unknown);
        result.Data.Staff[1].FullName.Should().BeNull();
    }

    private sealed record PositionRow(Guid Id, string Name, int SortOrder, bool IsActive);

    private sealed record StaffRow(Guid StaffUserId, string? FullName);

    private sealed record ScheduleRow(List<StaffRow> Staff);
}
