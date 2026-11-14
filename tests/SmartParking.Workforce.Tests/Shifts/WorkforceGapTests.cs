using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Persistence.Context;
using SmartParking.Workforce.Persistence.Repositories;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// Paths of the Workforce service that had no test after the split: staff self-service reads, face image validation,
/// default lot positions, unreadable review photos, Parking being down, and database conflicts.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class WorkforceGapTests : WorkforceApiTestBase
{
    private const string StaffBase = "/api/v1/staff";

    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public WorkforceGapTests(WorkforceApiFactory factory) : base(factory) { }

    private sealed record Scenario(TestUser Manager, ParkingLotData Lot, TestUser Staff, Shift Shift);

    /// <summary>
    /// A manager's lot, an 08:00–16:00 shift template and a staff member on duty there.
    /// </summary>
    /// <returns>The scenario.</returns>
    private async Task<Scenario> ArrangeAsync()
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
    /// Saves an assignment of the scenario's shift for the staff member.
    /// </summary>
    /// <param name="s">The scenario.</param>
    /// <param name="workDate">The day.</param>
    /// <returns>The assignment.</returns>
    private async Task<ShiftAssignment> AddShiftAsync(Scenario s, DateOnly workDate)
    {
        var assignment = ShiftAssignment.Create(
            s.Shift, s.Staff.UserId, workDate, ShiftTestData.Position(s.Shift), null, s.Manager.UserId, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.ShiftAssignments.Add(assignment);
            return await db.SaveChangesAsync();
        });
        return assignment;
    }

    // ---- Staff self-service reads ----

    [Fact]
    public async Task FaceChallenge_AsksToTurnLeftOrRight()
    {
        var staff = NewUser("Staff");

        var result = await GetAsync<ChallengeData>($"{StaffBase}/face-challenge", staff);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Challenge.Should().BeOneOf("turnLeft", "turnRight");
    }

    [Fact]
    public async Task MyAttendance_ListsOnlyEndedShifts_WithTheLotName()
    {
        var s = await ArrangeAsync();
        var ended = await AddShiftAsync(s, new DateOnly(2026, 11, 2));
        var notEnded = await AddShiftAsync(s, new DateOnly(2026, 11, 4));
        Factory.Clock.Set(notEnded.StartsAt.AddHours(1));
        try
        {
            var result = await GetAsync<List<AttendanceRow>>($"{StaffBase}/attendance?from=2026-11-01&to=2026-11-05", s.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Select(x => x.Id).Should().Equal(ended.Id);
            result.Data[0].LotName.Should().Be(s.Lot.Name);
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task MyAttendance_WithoutDates_CoversTheLast30Days()
    {
        var s = await ArrangeAsync();
        var recent = await AddShiftAsync(s, new DateOnly(2026, 11, 2));
        var tooOld = await AddShiftAsync(s, new DateOnly(2026, 9, 1));
        Factory.Clock.Set(new DateTimeOffset(2026, 11, 10, 5, 0, 0, TimeSpan.Zero));
        try
        {
            var result = await GetAsync<List<AttendanceRow>>($"{StaffBase}/attendance", s.Staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data!.Select(x => x.Id).Should().Contain(recent.Id).And.NotContain(tooOld.Id);
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task MyAttendance_FromAfterTo_Is400()
    {
        var result = await GetAsync<object>($"{StaffBase}/attendance?from=2026-11-05&to=2026-11-01", NewUser("Staff"));

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    // ---- Face image format (clock-in body) ----

    [Theory]
    [InlineData("data:image/jpeg,AQ==")] // not base64-encoded
    [InlineData("data:image/jpeg;base64,")] // empty payload
    [InlineData("data:image/jpeg;base64,@@@@")] // not valid base64
    [InlineData("image/jpeg;base64,AQ==")] // not a data URL
    public async Task ClockIn_WithABadFaceImage_Is400(string image)
    {
        var result = await PostAsync<object>(
            $"{StaffBase}/shifts/{Guid.NewGuid()}/clock-in",
            new { latitude = 10.7722m, longitude = 106.6988m, faceImages = new[] { image } },
            NewUser("Staff"));

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task ClockIn_WithATooLargeFaceImage_Is400()
    {
        var huge = "data:image/jpeg;base64," + Convert.ToBase64String(new byte[3 * 1024 * 1024]);

        var result = await PostAsync<object>(
            $"{StaffBase}/shifts/{Guid.NewGuid()}/clock-in",
            new { latitude = 10.7722m, longitude = 106.6988m, faceImages = new[] { huge } },
            NewUser("Staff"));

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    // ---- Default positions of a lot ----

    [Fact]
    public async Task Positions_OfALotWithNone_AreCreatedFromTheDefaults()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await GetAsync<List<PositionRow>>($"{ManagerBase}/{lot.Id}/positions", manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Select(x => x.Name).Should().Equal(LotPositionDefaults.DefaultPositions);
        result.Data.Select(x => x.SortOrder).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Positions_OfAKnownDemoLot_UseThatLotsList()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager, code: "lot-underground");

        var result = await GetAsync<List<PositionRow>>($"{ManagerBase}/{lot.Id}/positions", manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Select(x => x.Name).Should().Equal(LotPositionDefaults.PositionsByLotCode["lot-underground"]);
    }

    // ---- Review photos that cannot be read ----

    [Fact]
    public async Task FaceEnrollments_WithMissingOrUnreadablePhotos_ShowNoPhotos()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var noPhotos = Guid.NewGuid();
        var badCipher = Guid.NewGuid();
        var notJson = Guid.NewGuid();
        foreach (var staff in new[] { noPhotos, badCipher, notJson })
        {
            await PutStaffOnLotAsync(staff, lot.Id, manager.UserId);
        }

        await Factory.WithDbAsync(async db =>
        {
            var protector = Factory.Services.GetRequiredService<IFaceTemplateProtector>();
            var template = protector.Protect("[0.1,0.2]");
            db.FaceEnrollments.Add(FaceEnrollment.Create(noPhotos, template, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            db.FaceEnrollments.Add(FaceEnrollment.Create(badCipher, template, "not-encrypted", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            db.FaceEnrollments.Add(FaceEnrollment.Create(notJson, template, protector.Protect("{not json"), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        var result = await GetAsync<PagedData<EnrollmentRow>>($"{ManagerBase}/{lot.Id}/face-enrollments", manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Items.Select(x => x.StaffUserId).Should().BeEquivalentTo([noPhotos, badCipher, notJson]);
        result.Data.Items.Should().OnlyContain(x => x.Photos.Count == 0);
    }

    // ---- Parking down ----

    [Fact]
    public async Task ManagerRoute_WhenParkingIsDown_IsServiceUnavailable()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        Factory.Lots.Unavailable = true;
        try
        {
            var result = await GetAsync<object>($"{ManagerBase}/{lot.Id}/shifts", manager);

            result.Status.Should().Be(HttpStatusCode.InternalServerError, result.Body);
            result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        }
        finally
        {
            Factory.Lots.Unavailable = false;
        }
    }

    // ---- Database conflicts ----

    [Fact]
    public async Task Save_TwoPositionsWithTheSameName_IsAUniqueConstraintViolation()
    {
        var lotId = Guid.NewGuid();
        var act = () => Factory.WithDbAsync(async db =>
        {
            db.LotPositions.Add(LotPosition.Create(lotId, "Cổng vào", 10, DateTimeOffset.UtcNow));
            db.LotPositions.Add(LotPosition.Create(lotId, "Cổng vào", 20, DateTimeOffset.UtcNow));
            return await new UnitOfWork(db).SaveChangesAsync();
        });

        (await act.Should().ThrowAsync<UniqueConstraintViolationException>()).Which.InnerException!.InnerException
            .Should().BeOfType<SqlException>();
    }

    [Fact]
    public async Task Save_ARowSomeoneElseDeleted_IsAConflict()
    {
        var position = LotPosition.Create(Guid.NewGuid(), $"Vị trí {Tag()}", 10, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.LotPositions.Add(position);
            return await db.SaveChangesAsync();
        });

        var act = () => Factory.WithDbAsync(async db =>
        {
            var loaded = await db.LotPositions.SingleAsync(x => x.Id == position.Id);
            // Another request removes the row in the meantime
            await Factory.WithDbAsync(other => other.LotPositions.Where(x => x.Id == position.Id).ExecuteDeleteAsync());
            db.LotPositions.Remove(loaded);
            return await new UnitOfWork(db).SaveChangesAsync();
        });

        var error = (await act.Should().ThrowAsync<ConcurrencyException>()).Which;
        error.ErrorCode.Should().Be("CONFLICT");
        error.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.BadRequest); // team rule: conflicts are 400
        error.ErrorField.Should().BeNull();
        error.InnerException.Should().BeOfType<DbUpdateConcurrencyException>();
    }

    // ---- Pure rules ----

    [Fact]
    public void ScheduleRange_WithOnlyOneEnd_SpansAWeek()
    {
        var day = new DateOnly(2026, 11, 12);

        GetLotScheduleHandler.ResolveRange(day, null, day).Should().Be((day, day.AddDays(6)));
        GetLotScheduleHandler.ResolveRange(null, day, day).Should().Be((day.AddDays(-6), day));
    }

    [Fact]
    public async Task PaidWorkedMinutes_OfAnOldRowWithoutBreakTime_SubtractsTheWholeBreak()
    {
        // Rows scheduled before the break time existed (and copied over from the Parking DB) have a break length
        // but no break start.
        var s = await ArrangeAsync();
        var withBreak = Shift.Create(s.Lot.Id, $"Ca nghỉ {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, null, DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(withBreak, s.Staff.UserId, new DateOnly(2026, 11, 4), ShiftTestData.Position(withBreak),
            null, s.Manager.UserId, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(withBreak);
            db.ShiftAssignments.Add(assignment);
            await db.SaveChangesAsync();
            return await db.ShiftAssignments.Where(x => x.Id == assignment.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(a => a.BreakStartsAt, (DateTimeOffset?)null));
        });

        var oldRow = await Factory.WithDbAsync(db => db.ShiftAssignments.AsNoTracking().SingleAsync(x => x.Id == assignment.Id));

        oldRow.BreakStartsAt.Should().BeNull();
        ShiftClock.PaidWorkedMinutes(oldRow, oldRow.StartsAt, oldRow.EndsAt).Should().Be(7 * 60);
    }

    private sealed record ChallengeData(string Challenge);

    private sealed record AttendanceRow(Guid Id, string? LotName);

    private sealed record PositionRow(Guid Id, string Name, int SortOrder);

    private sealed record EnrollmentRow(Guid StaffUserId, IReadOnlyList<string> Photos);
}
