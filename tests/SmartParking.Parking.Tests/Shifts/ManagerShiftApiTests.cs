using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Shifts;

[Collection(ParkingApiCollection.Name)]
public sealed class ManagerShiftApiTests : ParkingApiTestBase
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 4, 1, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Initializes the manager shift API tests.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    public ManagerShiftApiTests(ParkingApiFactory factory) : base(factory)
    {
    }

    /// <summary>Checks create, read, update, deactivate, and overnight shift calculations.</summary>
    [Fact]
    public async Task ShiftCrud_OvernightShift_ReturnsExpectedValuesAndCanBeDeactivated()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var created = await CreateShiftAsync(lot.Id, manager, "Night", "22:00", "06:00", 60);
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        created.Data!.IsOvernight.Should().BeTrue();
        created.Data.PaidMinutes.Should().Be(420);

        var updated = await PutAsync<ShiftData>(
            $"{ShiftUrl(lot.Id)}/{created.Data.Id}",
            ShiftBody("Late night", "21:00", "05:00", 30),
            manager);
        updated.Status.Should().Be(HttpStatusCode.OK, updated.Body);
        updated.Data!.Name.Should().Be("Late night");
        updated.Data.PaidMinutes.Should().Be(450);

        var removed = await DeleteAsync<object>($"{ShiftUrl(lot.Id)}/{created.Data.Id}", manager);
        removed.Status.Should().Be(HttpStatusCode.OK, removed.Body);

        var active = await GetAsync<List<ShiftData>>(ShiftUrl(lot.Id), manager);
        active.Data.Should().BeEmpty();

        var all = await GetAsync<List<ShiftData>>($"{ShiftUrl(lot.Id)}?includeInactive=true", manager);
        all.Data.Should().ContainSingle(x => x.Id == created.Data.Id && !x.IsActive);
    }

    /// <summary>Checks active shift-name uniqueness within one lot.</summary>
    [Fact]
    public async Task CreateShift_DuplicateActiveName_ReturnsShiftNameTaken()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await CreateShiftAsync(lot.Id, manager, "Morning", "06:00", "14:00", 30);

        var duplicate = await CreateShiftAsync(lot.Id, manager, "Morning", "07:00", "15:00", 30);

        duplicate.Status.Should().Be(HttpStatusCode.BadRequest, duplicate.Body);
        duplicate.ErrorCode.Should().Be("SHIFT_NAME_TAKEN");
    }

    /// <summary>Checks invalid duration and break combinations.</summary>
    [Theory]
    [InlineData("08:00", "08:30", 0)]
    [InlineData("06:00", "23:00", 0)]
    [InlineData("08:00", "09:00", 60)]
    public async Task CreateShift_InvalidDurationOrBreak_ReturnsShiftTimeInvalid(
        string startTime,
        string endTime,
        int breakMinutes)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await CreateShiftAsync(lot.Id, manager, $"Invalid-{Tag()}", startTime, endTime, breakMinutes);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be("SHIFT_TIME_INVALID");
    }

    /// <summary>Checks that another manager receives a concealed not-found response.</summary>
    [Fact]
    public async Task ShiftEndpoint_AnotherManagersLot_ReturnsNotFound()
    {
        var owner = NewManager();
        var other = NewManager();
        var lot = await CreateOkAsync(owner);

        var result = await CreateShiftAsync(lot.Id, other, "Morning", "06:00", "14:00", 30);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
    }

    /// <summary>Checks atomic multi-day assignment snapshots and the schedule response shape.</summary>
    [Fact]
    public async Task AssignSchedule_MultipleDates_UsesUtcSnapshotsAndScheduleShape()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var manager = NewManager();
            var lot = await CreateOkAsync(manager);
            var staffId = Guid.NewGuid();
            Factory.StaffDirectory.Add(staffId, "Nguyen Van A");
            await PutStaffOnLotAsync(staffId, lot.Id, manager.UserId);
            var shift = await CreateShiftAsync(lot.Id, manager, "Night", "22:00", "06:00", 60);

            var assigned = await PostAsync<List<AssignmentData>>(
                ScheduleUrl(lot.Id),
                await AssignmentBodyAsync(shift.Data!.Id, staffId, ["2026-11-10", "2026-11-11"]),
                manager);

            assigned.Status.Should().Be(HttpStatusCode.Created, assigned.Body);
            assigned.Data.Should().HaveCount(2);
            assigned.Data![0].StartsAt.Should().Be(new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc));
            assigned.Data[0].EndsAt.Should().Be(new DateTime(2026, 11, 10, 23, 0, 0, DateTimeKind.Utc));
            assigned.Data[0].Phase.Should().Be("Upcoming");

            var schedule = await GetAsync<ScheduleData>(
                $"{ScheduleUrl(lot.Id)}?from=2026-11-10&to=2026-11-11",
                manager);
            schedule.Status.Should().Be(HttpStatusCode.OK, schedule.Body);
            schedule.Data!.From.Should().Be("2026-11-10");
            schedule.Data.To.Should().Be("2026-11-11");
            schedule.Data.Staff.Should().ContainSingle(x => x.StaffUserId == staffId && x.FullName == "Nguyen Van A");
            schedule.Data.Assignments.Should().HaveCount(2);

            using var json = JsonDocument.Parse(schedule.Body);
            var first = json.RootElement.GetProperty("data").GetProperty("assignments")[0];
            first.GetProperty("workDate").GetString().Should().Be("2026-11-10");
            // The API writes UTC instants with milliseconds and Z ("2026-11-10T15:00:00.000Z").
            first.GetProperty("startsAt").GetString().Should().EndWith("Z");
            DateTimeOffset.Parse(first.GetProperty("startsAt").GetString()!).Should()
                .Be(new DateTimeOffset(2026, 11, 10, 15, 0, 0, TimeSpan.Zero));
            DateTimeOffset.Parse(first.GetProperty("endsAt").GetString()!).Should()
                .Be(new DateTimeOffset(2026, 11, 10, 23, 0, 0, TimeSpan.Zero));

            var shiftJson = JsonDocument.Parse((await GetAsync<List<ShiftData>>(ShiftUrl(lot.Id), manager)).Body);
            var firstShift = shiftJson.RootElement.GetProperty("data")[0];
            firstShift.GetProperty("startTime").GetString().Should().Be("22:00");
            firstShift.GetProperty("endTime").GetString().Should().Be("06:00");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks that staff must currently belong to the target lot.</summary>
    [Fact]
    public async Task AssignSchedule_StaffNotOnLot_ReturnsStaffNotOnLot()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var manager = NewManager();
            var lot = await CreateOkAsync(manager);
            var shift = await CreateShiftAsync(lot.Id, manager, "Morning", "06:00", "14:00", 30);

            var result = await PostAsync<List<AssignmentData>>(
                ScheduleUrl(lot.Id),
                await AssignmentBodyAsync(shift.Data!.Id, Guid.NewGuid(), ["2026-11-10"]),
                manager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("STAFF_NOT_ON_LOT");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks cross-lot overlap detection for the same staff member.</summary>
    [Fact]
    public async Task AssignSchedule_OverlapAtAnotherLot_ReturnsShiftOverlap()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var targetManager = NewManager();
            var otherManager = NewManager();
            var targetLot = await CreateOkAsync(targetManager);
            var otherLot = await CreateOkAsync(otherManager);
            var staffId = Guid.NewGuid();
            Factory.StaffDirectory.Add(staffId, "Cross Lot Staff");
            await PutStaffOnLotAsync(staffId, targetLot.Id, targetManager.UserId);
            var targetShift = await CreateShiftAsync(targetLot.Id, targetManager, "Target", "08:00", "16:00", 30);
            var otherShift = await CreateShiftAsync(otherLot.Id, otherManager, "Other", "12:00", "20:00", 30);
            await AddAssignmentDirectlyAsync(otherShift.Data!.Id, staffId, new DateOnly(2026, 11, 10), otherManager.UserId);

            var result = await PostAsync<List<AssignmentData>>(
                ScheduleUrl(targetLot.Id),
                await AssignmentBodyAsync(targetShift.Data!.Id, staffId, ["2026-11-10"]),
                targetManager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("SHIFT_OVERLAP");
            result.Message.Should().Contain("2026-11-10");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks that past Vietnam work dates are rejected.</summary>
    [Fact]
    public async Task AssignSchedule_PastDate_ReturnsShiftDateInPast()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var manager = NewManager();
            var lot = await CreateOkAsync(manager);
            var staffId = Guid.NewGuid();
            await PutStaffOnLotAsync(staffId, lot.Id, manager.UserId);
            var shift = await CreateShiftAsync(lot.Id, manager, "Morning", "06:00", "14:00", 30);

            var result = await PostAsync<List<AssignmentData>>(
                ScheduleUrl(lot.Id),
                await AssignmentBodyAsync(shift.Data!.Id, staffId, ["2026-11-03"]),
                manager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("SHIFT_DATE_IN_PAST");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks that inactive shifts cannot receive new assignments.</summary>
    [Fact]
    public async Task AssignSchedule_InactiveShift_ReturnsShiftInactive()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var manager = NewManager();
            var lot = await CreateOkAsync(manager);
            var staffId = Guid.NewGuid();
            await PutStaffOnLotAsync(staffId, lot.Id, manager.UserId);
            var shift = await CreateShiftAsync(lot.Id, manager, "Morning", "06:00", "14:00", 30);
            await DeleteAsync<object>($"{ShiftUrl(lot.Id)}/{shift.Data!.Id}", manager);

            var result = await PostAsync<List<AssignmentData>>(
                ScheduleUrl(lot.Id),
                await AssignmentBodyAsync(shift.Data.Id, staffId, ["2026-11-10"]),
                manager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("SHIFT_INACTIVE");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks that a later failing date leaves the earlier valid date unsaved.</summary>
    [Fact]
    public async Task AssignSchedule_WhenLaterDateOverlaps_SavesNothingFromBatch()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var manager = NewManager();
            var otherManager = NewManager();
            var lot = await CreateOkAsync(manager);
            var otherLot = await CreateOkAsync(otherManager);
            var staffId = Guid.NewGuid();
            await PutStaffOnLotAsync(staffId, lot.Id, manager.UserId);
            var shift = await CreateShiftAsync(lot.Id, manager, "Target", "08:00", "16:00", 30);
            var blocker = await CreateShiftAsync(otherLot.Id, otherManager, "Blocker", "10:00", "12:00", 0);
            await AddAssignmentDirectlyAsync(blocker.Data!.Id, staffId, new DateOnly(2026, 11, 11), otherManager.UserId);

            var result = await PostAsync<List<AssignmentData>>(
                ScheduleUrl(lot.Id),
                await AssignmentBodyAsync(shift.Data!.Id, staffId, ["2026-11-10", "2026-11-11"]),
                manager);

            result.ErrorCode.Should().Be("SHIFT_OVERLAP");
            var saved = await Factory.WithDbAsync(db => db.ShiftAssignments
                .CountAsync(x => x.ShiftId == shift.Data.Id));
            saved.Should().Be(0);
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks that an unstarted assignment can be deleted.</summary>
    [Fact]
    public async Task DeleteAssignment_BeforeClockIn_RemovesIt()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var setup = await CreateAssignmentAsync(new DateOnly(2026, 11, 10));

            var result = await DeleteAsync<object>(
                $"{ScheduleUrl(setup.LotId)}/{setup.Assignment.Id}", setup.Manager);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            var exists = await Factory.WithDbAsync(db => db.ShiftAssignments.AnyAsync(x => x.Id == setup.Assignment.Id));
            exists.Should().BeFalse();
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>Checks that a clocked-in assignment cannot be deleted.</summary>
    [Fact]
    public async Task DeleteAssignment_AfterClockIn_ReturnsShiftAssignmentStarted()
    {
        Factory.Clock.Set(FixedNow);
        try
        {
            var setup = await CreateAssignmentAsync(new DateOnly(2026, 11, 10));
            await Factory.WithDbAsync(async db =>
            {
                var attendance = Attendance.Create(
                    setup.Assignment.Id,
                    setup.LotId,
                    setup.Assignment.StaffUserId,
                    FixedNow);
                attendance.ClockIn(FixedNow, null, null, null, true, FaceCheck.NotChecked, null);
                db.Attendances.Add(attendance);
                await db.SaveChangesAsync();
                return true;
            });

            var result = await DeleteAsync<object>(
                $"{ScheduleUrl(setup.LotId)}/{setup.Assignment.Id}", setup.Manager);

            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.ErrorCode.Should().Be("SHIFT_ASSIGNMENT_STARTED");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    /// <summary>
    /// Creates a future assignment through the manager API.
    /// </summary>
    /// <param name="date">The work date.</param>
    /// <returns>The assignment setup.</returns>
    private async Task<AssignmentSetup> CreateAssignmentAsync(DateOnly date)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staffId = Guid.NewGuid();
        await PutStaffOnLotAsync(staffId, lot.Id, manager.UserId);
        var shift = await CreateShiftAsync(lot.Id, manager, "Day", "08:00", "16:00", 30);
        var result = await PostAsync<List<AssignmentData>>(
            ScheduleUrl(lot.Id),
            await AssignmentBodyAsync(shift.Data!.Id, staffId, [date.ToString("yyyy-MM-dd")]),
            manager);
        result.Status.Should().Be(HttpStatusCode.Created, result.Body);
        return new AssignmentSetup(manager, lot.Id, result.Data!.Single());
    }

    /// <summary>
    /// Adds an active staff-on-lot row for schedule tests.
    /// </summary>
    /// <param name="staffId">The staff user identifier.</param>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="managerId">The assigning manager identifier.</param>
    private async Task PutStaffOnLotAsync(Guid staffId, Guid lotId, Guid managerId)
    {
        await Factory.WithDbAsync(async db =>
        {
            db.StaffAssignments.Add(StaffAssignment.Create(staffId, lotId, managerId, assignedFrom: FixedNow));
            await db.SaveChangesAsync();
            return true;
        });
    }

    /// <summary>
    /// Adds an existing cross-lot assignment directly for overlap tests.
    /// </summary>
    /// <param name="shiftId">The existing shift identifier.</param>
    /// <param name="staffId">The staff user identifier.</param>
    /// <param name="date">The work date.</param>
    /// <param name="managerId">The assigning manager identifier.</param>
    private async Task AddAssignmentDirectlyAsync(Guid shiftId, Guid staffId, DateOnly date, Guid managerId)
    {
        await Factory.WithDbAsync(async db =>
        {
            var shift = await db.Shifts.SingleAsync(x => x.Id == shiftId);
            db.ShiftAssignments.Add(ShiftAssignment.Create(shift, staffId, date, ShiftTestData.Position(shift, "Cổng vào"), null, managerId, FixedNow));
            await db.SaveChangesAsync();
            return true;
        });
    }

    /// <summary>
    /// Creates a shift through the manager API.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="manager">The lot manager.</param>
    /// <param name="name">The shift name.</param>
    /// <param name="startTime">The local start time.</param>
    /// <param name="endTime">The local end time.</param>
    /// <param name="breakMinutes">The unpaid break minutes.</param>
    /// <returns>The API result.</returns>
    private Task<ApiResult<ShiftData>> CreateShiftAsync(
        Guid lotId,
        TestUser manager,
        string name,
        string startTime,
        string endTime,
        int breakMinutes) =>
        PostAsync<ShiftData>(ShiftUrl(lotId), ShiftBody(name, startTime, endTime, breakMinutes), manager);

    /// <summary>
    /// Builds a shift request body.
    /// </summary>
    /// <param name="name">The shift name.</param>
    /// <param name="startTime">The local start time.</param>
    /// <param name="endTime">The local end time.</param>
    /// <param name="breakMinutes">The unpaid break minutes.</param>
    /// <returns>The request body.</returns>
    private static object ShiftBody(string name, string startTime, string endTime, int breakMinutes) => new
    {
        name,
        startTime,
        endTime,
        breakMinutes
    };

    /// <summary>
    /// Builds a multi-date assignment request body.
    /// </summary>
    /// <param name="shiftId">The shift identifier.</param>
    /// <param name="staffId">The staff user identifier.</param>
    /// <param name="dates">The yyyy-MM-dd work dates.</param>
    /// <returns>The request body.</returns>
    private async Task<object> AssignmentBodyAsync(Guid shiftId, Guid staffId, string[] dates)
    {
        var positionId = await Factory.WithDbAsync(async db =>
        {
            var lotId = await db.Shifts.Where(x => x.Id == shiftId).Select(x => x.ParkingLotId).FirstOrDefaultAsync();
            return lotId == Guid.Empty ? Guid.NewGuid() : await ShiftTestData.EnsurePositionIdAsync(db, lotId);
        });
        return new
        {
            shiftId,
            staffUserId = staffId,
            dates,
            positionId,
            note = "Gate A"
        };
    }

    /// <summary>
    /// Returns the lot shift route.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <returns>The route.</returns>
    private static string ShiftUrl(Guid lotId) => $"{ManagerBase}/{lotId}/shifts";

    /// <summary>
    /// Returns the lot schedule route.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <returns>The route.</returns>
    private static string ScheduleUrl(Guid lotId) => $"{ManagerBase}/{lotId}/schedule";

    private sealed record ShiftData(
        Guid Id,
        string Name,
        string StartTime,
        string EndTime,
        int BreakMinutes,
        bool IsOvernight,
        int PaidMinutes,
        bool IsActive);

    private sealed record AssignmentData(
        Guid Id,
        Guid ShiftId,
        string ShiftName,
        Guid StaffUserId,
        string WorkDate,
        string Position,
        string? Note,
        DateTime StartsAt,
        DateTime EndsAt,
        string Phase);

    private sealed record ScheduleStaffData(Guid StaffUserId, string? FullName);

    private sealed record ScheduleData(
        string From,
        string To,
        List<ScheduleStaffData> Staff,
        List<AssignmentData> Assignments);

    private sealed record AssignmentSetup(TestUser Manager, Guid LotId, AssignmentData Assignment);
}
