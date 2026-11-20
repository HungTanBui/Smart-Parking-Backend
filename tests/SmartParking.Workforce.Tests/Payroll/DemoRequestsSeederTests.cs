using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Workforce.Persistence.Seed;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Payroll;

/// <summary>
/// The demo requests are seeded at whatever time the service starts, so their shift swaps must only use shifts
/// that have not started yet, on both sides of the exchange.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class DemoRequestsSeederTests : WorkforceApiTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public DemoRequestsSeederTests(WorkforceApiFactory factory) : base(factory) { }

    /// <summary>
    /// At 07:00 in Vietnam the morning shifts have started while the afternoon ones are more than six hours away:
    /// a swap must not offer an afternoon shift for a colleague's morning shift of the same day.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task SwapsSeededEarlyInTheMorning_OnlyExchangeShiftsThatHaveNotStarted()
    {
        // A date far from the other demo tests, so the demo staff are free on these days.
        var now = new DateTimeOffset(2027, 3, 10, 0, 0, 0, TimeSpan.Zero); // 07:00 in Vietnam, a Wednesday
        var underground = Factory.Lots.AddLot(DemoAccounts.Manager.UserId);
        var outdoor = Factory.Lots.AddLot(DemoAccounts.OutdoorManager.UserId);
        foreach (var s in DemoAccounts.Staff)
        {
            Factory.Lots.PutStaff(s.UserId, underground.Id);
        }

        foreach (var s in DemoAccounts.OutdoorStaff)
        {
            Factory.Lots.PutStaff(s.UserId, outdoor.Id);
        }

        var lots = new Dictionary<string, Guid> { [DemoScheduleSeeder.UndergroundLotCode] = underground.Id, [DemoScheduleSeeder.OutdoorLotCode] = outdoor.Id };
        Task<Guid?> Resolve(string code) => Task.FromResult<Guid?>(lots.TryGetValue(code, out var id) ? id : null);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Persistence.Context.WorkforceDbContext>();
            await DemoScheduleSeeder.SeedAsync(db, Resolve, now);
            var seed = () => DemoRequestsSeeder.SeedAsync(db, Resolve, now);
            await seed.Should().NotThrowAsync();
        }

        var lotIds = new[] { underground.Id, outdoor.Id };
        var swaps = await Factory.WithDbAsync(db => db.ShiftSwapRequests.Where(s => lotIds.Contains(s.ParkingLotId))
            .Select(s => new { s.RequesterAssignmentId, s.ColleagueAssignmentId }).ToListAsync());
        swaps.Should().NotBeEmpty();
        var used = swaps.SelectMany(s => new Guid?[] { s.RequesterAssignmentId, s.ColleagueAssignmentId }).OfType<Guid>().ToList();
        var starts = await Factory.WithDbAsync(db => db.ShiftAssignments.Where(a => used.Contains(a.Id)).Select(a => a.StartsAt).ToListAsync());
        starts.Should().HaveCount(used.Count).And.OnlyContain(s => s > now);
    }
}
