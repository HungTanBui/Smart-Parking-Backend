using SmartParking.Workforce.Domain.Services;
using System.Net;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Persistence.Seed;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>Fixed break window of a shift and duty positions per parking lot.</summary>
[Collection(WorkforceApiCollection.Name)]
public sealed class ShiftBreakAndPositionTests : WorkforceApiTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 1, 0, 0, TimeSpan.Zero);

    public ShiftBreakAndPositionTests(WorkforceApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public void Shift_BreakInsideShift_KeepsWindowAndSnapshotsItOnAssignments()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(10, 0), Now);

        shift.BreakStartTime.Should().Be(new TimeOnly(10, 0));
        shift.BreakOffsetMinutes.Should().Be(240);

        var assignment = ShiftAssignment.Create(
            shift, Guid.NewGuid(), new DateOnly(2026, 11, 10), ShiftTestData.Position(shift), null, Guid.NewGuid(), Now);
        // 10:00 Vietnam time = 03:00 UTC
        assignment.BreakStartsAt.Should().Be(new DateTimeOffset(2026, 11, 10, 3, 0, 0, TimeSpan.Zero));
        assignment.PositionName.Should().Be("Trực quầy");

        var dto = AssignmentDto.From(assignment, shift.Name, attendance: null, Now);
        dto.BreakEndsAt.Should().Be(new DateTime(2026, 11, 10, 3, 30, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Shift_OvernightBreakAfterMidnight_IsAccepted()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca đêm", new TimeOnly(22, 0), new TimeOnly(6, 0), 45, new TimeOnly(2, 0), Now);

        shift.BreakOffsetMinutes.Should().Be(240);
        ShiftDto.From(shift).BreakEndTime.Should().Be("02:45");
    }

    [Theory]
    [InlineData(6, 0)]   // starts with the shift
    [InlineData(13, 45)] // runs past the end
    [InlineData(15, 0)]  // outside the shift
    public void Shift_BreakOutsideShift_Throws(int hour, int minute)
    {
        var act = () => Shift.Create(
            Guid.NewGuid(), "Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(hour, minute), Now);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("breakStartTime");
    }

    [Fact]
    public void Shift_NoBreakStartGiven_UsesMiddleOfShiftAndNoBreakClearsIt()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, null, Now);
        shift.BreakStartTime.Should().Be(new TimeOnly(9, 45));

        shift.Update("Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 0, new TimeOnly(10, 0));
        shift.BreakStartTime.Should().BeNull();
        shift.BreakOffsetMinutes.Should().BeNull();
    }

    [Fact]
    public void Assignment_PositionOfAnotherLot_Throws()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 0, null, Now);
        var otherLotPosition = LotPosition.Create(Guid.NewGuid(), "Cổng vào", 10, Now);

        var act = () => ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 11, 10), otherLotPosition, null, Guid.NewGuid(), Now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Seeder_KnownAndUnknownLots_GetTheirStartingLists()
    {
        LotPositionDefaults.PositionsFor("lot-underground").Should().Contain("Khu sạc EV");
        LotPositionDefaults.PositionsFor("some-new-lot").Should().Equal(LotPositionDefaults.DefaultPositions);
    }

    [Fact]
    public async Task ShiftApi_BreakStartTime_IsSavedAndValidated()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var url = $"/api/v1/manager/parking-lots/{lot.Id}/shifts";

        var created = await PostAsync<ShiftData>(
            url, new { name = "Ca sáng", startTime = "06:00", endTime = "14:00", breakMinutes = 30, breakStartTime = "10:00" }, manager);
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        created.Data!.BreakStartTime.Should().Be("10:00");
        created.Data.BreakEndTime.Should().Be("10:30");

        var invalid = await PostAsync<ShiftData>(
            url, new { name = "Ca chiều", startTime = "14:00", endTime = "22:00", breakMinutes = 30, breakStartTime = "23:00" }, manager);
        invalid.Status.Should().Be(HttpStatusCode.BadRequest, invalid.Body);
        invalid.ErrorCode.Should().Be(ShiftMessages.ShiftBreakInvalidCode);
    }

    [Fact]
    public async Task PositionApi_Crud_ListsInOrderRejectsDuplicatesAndHidesDeactivated()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var url = $"/api/v1/manager/parking-lots/{lot.Id}/positions";

        var gate = await PostAsync<PositionData>(url, new { name = "Cổng vào", sortOrder = 20 }, manager);
        gate.Status.Should().Be(HttpStatusCode.Created, gate.Body);
        var ev = await PostAsync<PositionData>(url, new { name = "Khu sạc EV", sortOrder = 10 }, manager);
        ev.Status.Should().Be(HttpStatusCode.Created, ev.Body);

        var duplicate = await PostAsync<PositionData>(url, new { name = "Cổng vào", sortOrder = 30 }, manager);
        duplicate.Status.Should().Be(HttpStatusCode.BadRequest, duplicate.Body);
        duplicate.ErrorCode.Should().Be(ShiftMessages.PositionNameTakenCode);

        var renamed = await PutAsync<PositionData>(
            $"{url}/{gate.Data!.Id}", new { name = "Cổng vào A", sortOrder = 5, isActive = true }, manager);
        renamed.Status.Should().Be(HttpStatusCode.OK, renamed.Body);

        var list = await GetAsync<List<PositionData>>(url, manager);
        list.Data!.Select(x => x.Name).Should().Equal("Cổng vào A", "Khu sạc EV");

        var removed = await DeleteAsync<object>($"{url}/{ev.Data!.Id}", manager);
        removed.Status.Should().Be(HttpStatusCode.OK, removed.Body);
        (await GetAsync<List<PositionData>>(url, manager)).Data!.Should().ContainSingle();
        (await GetAsync<List<PositionData>>($"{url}?includeInactive=true", manager)).Data!.Should().HaveCount(2);
    }

    [Fact]
    public async Task PositionApi_OtherManagersLot_IsForbidden()
    {
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);

        var result = await PostAsync<PositionData>(
            $"/api/v1/manager/parking-lots/{lot.Id}/positions", new { name = "Cổng vào", sortOrder = 10 }, NewManager());

        result.Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    private sealed record ShiftData(Guid Id, string Name, int BreakMinutes, string? BreakStartTime, string? BreakEndTime);

    private sealed record PositionData(Guid Id, string Name, int SortOrder, bool IsActive);
}
