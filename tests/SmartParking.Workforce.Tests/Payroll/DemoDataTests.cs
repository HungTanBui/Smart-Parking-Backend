using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Workforce.API.Seed;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Persistence.Seed;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Payroll;

/// <summary>
/// The demo data (as the app seeds it in Development) shows every feature: payroll of every contract type, payslips
/// released to staff, and overtime, leave and swap requests in every state. Seeding twice adds nothing.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class DemoDataTests : WorkforceApiTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public DemoDataTests(WorkforceApiFactory factory) : base(factory) { }

    [Fact]
    public async Task DemoSeed_CoversEveryFeature_AndIsIdempotent()
    {
        var underground = Factory.Lots.AddLot(DemoAccounts.Manager.UserId, DemoScheduleSeeder.UndergroundLotCode);
        var outdoor = Factory.Lots.AddLot(DemoAccounts.OutdoorManager.UserId, DemoScheduleSeeder.OutdoorLotCode);
        Factory.StaffDirectory.Add(DemoAccounts.Manager.UserId, DemoAccounts.Manager.FullName);
        Factory.StaffDirectory.Add(DemoAccounts.OutdoorManager.UserId, DemoAccounts.OutdoorManager.FullName);
        foreach (var s in DemoAccounts.Staff)
        {
            Factory.Lots.PutStaff(s.UserId, underground.Id);
            Factory.StaffDirectory.Add(s.UserId, s.FullName);
        }

        foreach (var s in DemoAccounts.OutdoorStaff)
        {
            Factory.Lots.PutStaff(s.UserId, outdoor.Id);
            Factory.StaffDirectory.Add(s.UserId, s.FullName);
        }

        var lots = new Dictionary<string, Guid> { [DemoScheduleSeeder.UndergroundLotCode] = underground.Id, [DemoScheduleSeeder.OutdoorLotCode] = outdoor.Id };
        Task<Guid?> Resolve(string code) => Task.FromResult<Guid?>(lots.TryGetValue(code, out var id) ? id : null);
        var demoLots = new List<(Guid, Guid)> { (underground.Id, DemoAccounts.Manager.UserId), (outdoor.Id, DemoAccounts.OutdoorManager.UserId) };

        async Task<int> SeedAllAsync()
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Persistence.Context.WorkforceDbContext>();
            var now = DateTimeOffset.UtcNow;
            await DemoScheduleSeeder.SeedAsync(db, Resolve, now);
            await PayrollSeeder.SeedDemoProfilesAsync(db, now);
            await DemoRequestsSeeder.SeedAsync(db, Resolve, now);
            return await DemoPayrollSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<ISender>(), demoLots, now);
        }

        var periods = await SeedAllAsync();
        var again = await SeedAllAsync();

        periods.Should().Be(4); // 2 lots, for 2 months, each run by its own manager
        again.Should().Be(0);
        var lotIds = new[] { underground.Id, outdoor.Id };
        var stored = await Factory.WithDbAsync(db => db.PayrollPeriods.Include(p => p.Payslips)
            .Where(p => lotIds.Contains(p.ParkingLotId)).ToListAsync());
        stored.Count(p => p.Status == PayrollPeriodStatus.Paid).Should().Be(2);
        stored.Count(p => p.Status == PayrollPeriodStatus.Draft).Should().Be(2);
        stored.Where(p => p.Status == PayrollPeriodStatus.Paid)
            .Should().OnlyContain(p => p.ApprovedBy == (p.ParkingLotId == underground.Id ? DemoAccounts.Manager.UserId : DemoAccounts.OutdoorManager.UserId));
        var contracts = stored.SelectMany(p => p.Payslips).Select(s => s.ContractType).Distinct().ToList();
        contracts.Should().Contain([ContractType.FullTime, ContractType.PartTime, ContractType.Probation, ContractType.Seasonal]);
        stored.SelectMany(p => p.Payslips).Should().OnlyContain(s => s.Net > 0);

        var lines = await Factory.WithDbAsync(db => db.Set<PayslipLine>().Select(l => l.Code).Distinct().ToListAsync());
        lines.Should().Contain(["BASE", "NIGHT", "WORK_REST", "OT_NORMAL", "OT_NORMAL_NIGHT", "BHXH", "PIT", "MEAL", "POSITION", "RESPONSIBILITY"]);

        var overtime = await Factory.WithDbAsync(db => db.OvertimeRequests.Where(o => lotIds.Contains(o.ParkingLotId)).Select(o => o.Status).ToListAsync());
        overtime.Should().Contain([OvertimeStatus.Pending, OvertimeStatus.Approved, OvertimeStatus.Rejected]);
        var leave = await Factory.WithDbAsync(db => db.LeaveRequests.Where(l => lotIds.Contains(l.ParkingLotId)).Select(l => l.Status).ToListAsync());
        leave.Should().Contain([RequestStatus.Pending, RequestStatus.Approved, RequestStatus.Rejected]);
        var swaps = await Factory.WithDbAsync(db => db.ShiftSwapRequests.Where(s => lotIds.Contains(s.ParkingLotId)).Select(s => s.Status).ToListAsync());
        swaps.Should().Contain([RequestStatus.Pending, RequestStatus.Accepted]);

        // staff3@gmail.com (outdoor lot) sees the released month's payslip
        var staff3 = DemoAccounts.OutdoorStaff[0].UserId;
        var token = Factory.CreateToken(staff3, Factory.Sessions.StartSession(staff3), "Staff");
        var mine = await SendWithTokenAsync<List<object>>(HttpMethod.Get, "/api/v1/staff/payslips", null, token);
        mine.Status.Should().Be(HttpStatusCode.OK, mine.Body);
        mine.Data.Should().ContainSingle();

        // The demo swap waiting for the manager can really be approved (same-day exchange, no overlap)
        var accepted = await Factory.WithDbAsync(db => db.ShiftSwapRequests.Where(x => x.ParkingLotId == underground.Id && x.Status == RequestStatus.Accepted)
            .Select(x => x.Id).SingleAsync());
        var manager = DemoAccounts.Manager.UserId;
        var managerToken = Factory.CreateToken(manager, Factory.Sessions.StartSession(manager), "Manager");
        var approved = await SendWithTokenAsync<object>(HttpMethod.Post, $"{ManagerBase}/{underground.Id}/payroll/swaps/{accepted}/review",
            new { approve = true }, managerToken);
        approved.Status.Should().Be(HttpStatusCode.OK, approved.Body);

        // Profiles of several people come back sorted by name
        var lotProfiles = await SendWithTokenAsync<List<NamedView>>(HttpMethod.Get, $"{ManagerBase}/{underground.Id}/payroll/profiles", null, managerToken);
        lotProfiles.Data!.Select(p => p.FullName).Should().BeInAscendingOrder(StringComparer.CurrentCultureIgnoreCase);

        // Managers are not on the payroll any more: no salary profile, no manager pay grade
        var managerIds = new[] { DemoAccounts.Manager.UserId, DemoAccounts.OutdoorManager.UserId };
        (await Factory.WithDbAsync(db => db.SalaryProfiles.CountAsync(p => managerIds.Contains(p.StaffUserId)))).Should().Be(0);
    }

    private sealed record NamedView(Guid StaffUserId, string? FullName);
}
