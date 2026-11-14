using System.Net;
using SmartParking.Workforce.Application.Features.FaceEnrollment;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// Read paths that return nothing (no current shift, no face enrollment, empty board and summary), range checks of
/// the summary, a shift break that does not fit, and enrollment while the face key is missing.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class ReadPathGapTests : WorkforceApiTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public ReadPathGapTests(WorkforceApiFactory factory) : base(factory) { }

    [Fact]
    public async Task CurrentShift_WhenTheOnlyShiftHasEnded_IsNothing()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewUser("Staff");
        await PutStaffOnLotAsync(staff.UserId, lot.Id, manager.UserId);
        var shift = Shift.Create(lot.Id, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, staff.UserId, new DateOnly(2026, 11, 4), ShiftTestData.Position(shift),
            null, manager.UserId, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            db.ShiftAssignments.Add(assignment);
            return await db.SaveChangesAsync();
        });
        // Still today in Vietnam, but well past the clock-out cutoff
        Factory.Clock.Set(assignment.EndsAt.AddHours(5));
        try
        {
            var result = await GetAsync<object>("/api/v1/staff/shifts/current", staff);

            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            result.Data.Should().BeNull();
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task MyFace_BeforeEnrolling_IsNothing()
    {
        var result = await GetAsync<object>("/api/v1/staff/face", NewUser("Staff"));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data.Should().BeNull();
    }

    [Fact]
    public async Task BoardAndSummary_OfALotWithNoShifts_AreEmpty()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var board = await GetAsync<PagedData<object>>($"{ManagerBase}/{lot.Id}/attendance?from=2026-11-01&to=2026-11-07&status=all", manager);
        var summary = await GetAsync<List<object>>($"{ManagerBase}/{lot.Id}/attendance/summary?from=2026-11-01&to=2026-11-07", manager);

        board.Status.Should().Be(HttpStatusCode.OK, board.Body);
        board.Data!.Items.Should().BeEmpty();
        summary.Status.Should().Be(HttpStatusCode.OK, summary.Body);
        summary.Data.Should().BeEmpty();
    }

    [Theory]
    [InlineData("2026-11-10", "2026-11-01")] // to before from
    [InlineData("2026-09-01", "2026-11-05")] // more than 62 days
    public async Task Summary_WithABadRange_Is400(string from, string to)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await GetAsync<object>($"{ManagerBase}/{lot.Id}/attendance/summary?from={from}&to={to}", manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task UpdateShift_WithABreakThatDoesNotFitTheShift_Is400()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var shift = Shift.Create(lot.Id, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            return await db.SaveChangesAsync();
        });

        var result = await PutAsync<object>($"{ManagerBase}/{lot.Id}/shifts/{shift.Id}",
            new { name = shift.Name, startTime = "08:00", endTime = "16:00", breakMinutes = 480, breakStartTime = "08:00" }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
    }

    [Fact]
    public async Task Enroll_WhenTheFaceKeyIsNotConfigured_IsFaceServiceUnavailable()
    {
        var protector = new Mock<IFaceTemplateProtector>();
        protector.SetupGet(x => x.IsConfigured).Returns(false);
        var vision = new Mock<IVisionFaceClient>();
        var handler = new EnrollMyFaceHandler(Mock.Of<IFaceEnrollmentRepository>(), new FakeParkingLotGateway(), vision.Object,
            protector.Object, Mock.Of<IUnitOfWork>(), TimeProvider.System);

        var act = () => handler.Handle(new EnrollMyFaceCommand(Guid.NewGuid(), ["data:image/jpeg;base64,AQ=="], "turnLeft", true), default);

        await act.Should().ThrowAsync<FaceServiceUnavailableException>();
        vision.VerifyNoOtherCalls();
    }
}
