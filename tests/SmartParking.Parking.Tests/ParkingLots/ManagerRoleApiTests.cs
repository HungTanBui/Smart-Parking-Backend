using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.ParkingStructure;

namespace SmartParking.Parking.Tests.ParkingLots;

public record HourlyTrafficData(int Hour, int CheckIns, int CheckOuts);

public record DailyTrafficData(string Date, int CheckIns, int CheckOuts);

public record FloorOccupancyData(Guid FloorId, int FloorNumber, string Name, string Status, int Total, int Available, int Reserved,
    int Occupied, int Maintenance, int Unavailable, double OccupancyRate);

public record SlotTypeUsageData(string SlotType, int Total, int InUse);

public record RevenueByMethodData(string Method, long Amount, int Count);

public record DashboardPaymentItemData(Guid Id, string TransactionReference, long Amount, long RefundedAmount,
    string PaymentMethod, string PaymentType, string OrderReferenceId, DateTime PaidAtUtc, string OrderInfo,
    string VehiclePlate = "", string VehicleType = "", string TransactionType = "");

public record DashboardRevenueData(long TotalRevenue, long MonthlyRevenue, long DailyRevenue, long RangeRevenue,
    long TotalRefunded, int TotalTransactions, List<RevenueByMethodData> ByMethod, List<DashboardPaymentItemData> RecentPayments);

public record DashboardPricingData(int Version, int FirstBlockMinutes, long FirstBlockPrice, long HourlyPrice, long OvernightFee,
    long MonthlyFee, decimal MaxDynamicMultiplier);

public record DashboardData(Guid LotId, string LotName, string LotStatus, string FromDate, string ToDate, SlotStatsData Occupancy,
    int CheckIns, int CheckOuts, int? PeakHour, int PeakHourCheckIns, double? AverageParkingMinutes,
    List<HourlyTrafficData> Hourly, List<DailyTrafficData> Daily, List<FloorOccupancyData> Floors,
    List<SlotTypeUsageData> SlotTypes, DashboardPricingData? Pricing, DashboardRevenueData? Revenue, string RevenueNote);

/// <summary>
/// TASK_MANAGER_ROLE: the admin creates lots and assigns them to managers; a manager (lot owner) only sees and runs
/// the lots assigned to them; the dashboard of a lot.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ManagerRoleApiTests : ParkingApiTestBase
{
    public ManagerRoleApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string Dashboard(Guid lotId, string query = "") => $"{ManagerBase}/{lotId}/dashboard{query}";

    private Task<ApiResult<object>> PatchSlotStatusAsync(Guid lotId, string code, int status, TestUser? user = null) =>
        PatchAsync<object>($"/api/v1/slots/{code}/status?lotId={lotId}", new { status, plateNumber = "51K12345" }, user ?? NewAdmin());

    // ── Roles ───────────────────────────────────────────────────────────

    [Fact]
    public async Task AdminRoutes_AreForAdmins_ManagerRoutes_AreForManagers()
    {
        var admin = NewAdmin();
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        // Lot owner work is not for admins (nor for customers / staff)
        (await PutAsync<object>(ManagerItemUrl(lot.Id), LotBody($"Bãi {Tag()}"), admin)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<object>(ManagerBase, admin)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<object>(Dashboard(lot.Id), NewUser("Staff"))).Status.Should().Be(HttpStatusCode.Forbidden);

        // Creating lots, assigning managers and deactivating are not for managers
        (await CreateAsync(LotBody($"Bãi {Tag()}"), manager)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PutAsync<object>(AssignManagerUrl(lot.Id), new { managerId = manager.UserId }, manager)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>(DeactivateUrl(lot.Id), null, manager)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<object>(AdminBase, manager)).Status.Should().Be(HttpStatusCode.Forbidden);

        (await Client.GetAsync(ManagerBase)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Manager_SeesAndRunsOnlyTheirOwnLots()
    {
        var owner = NewManager();
        var other = NewManager();
        var tag = Tag();
        var mine = await CreateOkAsync(owner, $"Bãi của tôi {tag}");
        var theirs = await CreateOkAsync(other, $"Bãi người khác {tag}");

        var myLots = await GetAsync<PagedData<ParkingLotData>>($"{ManagerBase}?search={tag}", owner);
        myLots.Status.Should().Be(HttpStatusCode.OK, myLots.Body);
        myLots.Data!.Items.Select(x => x.Id).Should().Equal(mine.Id);
        myLots.Body.Should().NotContain("managerId", "the caller is the manager: their own id is not echoed");

        (await GetAsync<ParkingLotData>(ManagerItemUrl(mine.Id), owner)).Status.Should().Be(HttpStatusCode.OK);

        // Another manager's lot answers 404 on every lot-owner endpoint
        var hidden = await GetAsync<object>(ManagerItemUrl(theirs.Id), owner);
        hidden.Status.Should().Be(HttpStatusCode.NotFound);
        hidden.Message.Should().Be("Không tìm thấy bãi đỗ.");
        (await PutAsync<object>(ManagerItemUrl(theirs.Id), LotBody($"Bãi {Tag()}"), owner)).Status.Should().Be(HttpStatusCode.NotFound);
        (await PatchAsync<object>(StatusUrl(theirs.Id), new { status = "Closed" }, owner)).Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync<object>($"{ManagerBase}/{theirs.Id}/floors", new { floorNumber = 0, name = "G" }, owner)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>(Dashboard(theirs.Id), owner)).Status.Should().Be(HttpStatusCode.NotFound);

        // Public reads are still open to everyone
        (await GetLotAsync(theirs.Id)).Status.Should().Be(HttpStatusCode.OK);
        (await GetLotAsync(theirs.Id)).Data!.ManagerId.Should().BeNull("the manager id is not public");
    }

    [Fact]
    public async Task Admin_AssignsChangesAndRemovesTheManager()
    {
        var admin = NewAdmin();
        var first = NewManager();
        var second = NewManager();
        var lot = await CreateOkAsync(admin);
        lot.ManagerId.Should().BeNull();
        (await GetAsync<object>(ManagerItemUrl(lot.Id), first)).Status.Should().Be(HttpStatusCode.NotFound);

        var assign = await PutAsync<ParkingLotData>(AssignManagerUrl(lot.Id), new { managerId = first.UserId }, admin);
        assign.Status.Should().Be(HttpStatusCode.OK, assign.Body);
        assign.Message.Should().Be("Đã giao bãi đỗ cho quản lý.");
        assign.Data!.ManagerId.Should().Be(first.UserId);
        (await GetAsync<object>(ManagerItemUrl(lot.Id), first)).Status.Should().Be(HttpStatusCode.OK);

        (await PutAsync<ParkingLotData>(AssignManagerUrl(lot.Id), new { managerId = second.UserId }, admin)).Data!.ManagerId.Should().Be(second.UserId);
        (await GetAsync<object>(ManagerItemUrl(lot.Id), first)).Status.Should().Be(HttpStatusCode.NotFound, "the lot moved to another manager");
        (await GetAsync<object>(ManagerItemUrl(lot.Id), second)).Status.Should().Be(HttpStatusCode.OK);

        var remove = await PutAsync<ParkingLotData>(AssignManagerUrl(lot.Id), new { managerId = (Guid?)null }, admin);
        remove.Message.Should().Be("Đã bỏ quản lý của bãi đỗ.");
        remove.Data!.ManagerId.Should().BeNull();

        (await PutAsync<object>(AssignManagerUrl(lot.Id), new { managerId = Guid.Empty }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PutAsync<object>(AssignManagerUrl(Guid.NewGuid()), new { managerId = first.UserId }, admin)).Status.Should().Be(HttpStatusCode.NotFound);

        var all = await GetAsync<PagedData<ParkingLotData>>($"{AdminBase}?search={Uri.EscapeDataString(lot.Name)}", admin);
        all.Data!.Items.Should().ContainSingle(x => x.Id == lot.Id && x.ManagerId == null);
    }

    [Fact]
    public async Task Manager_StillSeesALotDeactivatedByTheAdmin()
    {
        var manager = NewManager();
        var tag = Tag();
        var lot = await CreateOkAsync(manager, $"Bãi ngừng {tag}");
        (await PostAsync<object>(DeactivateUrl(lot.Id), null, NewAdmin())).Status.Should().Be(HttpStatusCode.OK);

        (await GetAsync<PagedData<ParkingLotData>>($"{ManagerBase}?search={tag}", manager)).Data!.Items
            .Should().ContainSingle(x => x.Id == lot.Id && !x.IsActive);
        (await GetAsync<ParkingLotData>(ManagerItemUrl(lot.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
        (await GetLotAsync(lot.Id)).Status.Should().Be(HttpStatusCode.NotFound, "hidden from the public");
    }

    // ── Dashboard ───────────────────────────────────────────────────────

    [Fact]
    public async Task Dashboard_ShowsOccupancyTrafficFloorsSlotTypesAndPricing()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var ground = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, manager)).Data!;
        var first = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 1, name = "Tầng 1" }, manager)).Data!;
        var zoneA = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{ground.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, manager)).Data!;
        var zoneB = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{first.Id}/zones", new { zoneCode = "B", zoneName = "Khu B" }, manager)).Data!;
        await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zoneA.Id}/slots/bulk", new { count = 4 }, manager);
        await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zoneB.Id}/slots/bulk", new { count = 2, slotType = "EV" }, manager);

        // Two cars park on G-A01 one after the other, one car is still on G-A02, 1-B01 is booked
        (await PatchSlotStatusAsync(lot.Id, "G-A01", 2)).Status.Should().Be(HttpStatusCode.OK);
        (await PatchSlotStatusAsync(lot.Id, "G-A01", 0)).Status.Should().Be(HttpStatusCode.OK);
        (await PatchSlotStatusAsync(lot.Id, "G-A01", 2)).Status.Should().Be(HttpStatusCode.OK);
        (await PatchSlotStatusAsync(lot.Id, "G-A02", 2)).Status.Should().Be(HttpStatusCode.OK);
        (await PatchSlotStatusAsync(lot.Id, "1-B01", 1)).Status.Should().Be(HttpStatusCode.OK);

        var result = await GetAsync<DashboardData>(Dashboard(lot.Id), manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var d = result.Data!;
        d.LotId.Should().Be(lot.Id);
        d.Occupancy.Should().Be(new SlotStatsData(6, 3, 1, 2, 0, 50.0));

        // Default range: the last 7 days (Vietnam time) up to today
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        d.ToDate.Should().Be(today.ToString("yyyy-MM-dd"));
        d.FromDate.Should().Be(today.AddDays(-6).ToString("yyyy-MM-dd"));
        d.Daily.Should().HaveCount(7);
        d.Daily[^1].Should().Be(new DailyTrafficData(today.ToString("yyyy-MM-dd"), 3, 1));

        d.CheckIns.Should().Be(3);
        d.CheckOuts.Should().Be(1);
        d.Hourly.Should().HaveCount(24);
        d.Hourly.Sum(h => h.CheckIns).Should().Be(3);
        d.PeakHour.Should().Be(DateTime.UtcNow.AddHours(7).Hour);
        d.PeakHourCheckIns.Should().Be(3);
        d.AverageParkingMinutes.Should().NotBeNull().And.BeLessThan(1);

        d.Floors.Select(f => (f.Name, f.Total, f.Occupied, f.Reserved)).Should().Equal(("Tầng trệt", 4, 2, 0), ("Tầng 1", 2, 0, 1));
        d.SlotTypes.Should().HaveCount(2)
            .And.Contain(new SlotTypeUsageData("Standard", 4, 2))
            .And.Contain(new SlotTypeUsageData("EV", 2, 1));
        d.SlotTypes.Select(s => s.SlotType).Should().NotContain(new[] { "VIP", "Handicap", "SubscriptionOnly" });
        d.Pricing!.HourlyPrice.Should().Be(10_000);
        d.Revenue.Should().BeNull();
        d.RevenueNote.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Dashboard_DateRange_IsValidated_AndEmptyRangeHasNoTraffic()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var range = await GetAsync<DashboardData>(Dashboard(lot.Id, "?from=2026-01-01&to=2026-01-31"), manager);
        range.Status.Should().Be(HttpStatusCode.OK, range.Body);
        range.Data!.Daily.Should().HaveCount(31);
        range.Data.CheckIns.Should().Be(0);
        range.Data.PeakHour.Should().BeNull();
        range.Data.AverageParkingMinutes.Should().BeNull();

        var reversed = await GetAsync<DashboardData>(Dashboard(lot.Id, "?from=2026-02-01&to=2026-01-01"), manager);
        reversed.Status.Should().Be(HttpStatusCode.BadRequest);
        reversed.Errors.Should().ContainKey("from");

        (await GetAsync<DashboardData>(Dashboard(lot.Id, "?from=2026-01-01&to=2026-06-01"), manager)).Errors.Should().ContainKey("to");
    }

    [Fact]
    public async Task Dashboard_ReconcilesExpiredHolds_LiveBookings_AndRevenue()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var ground = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, manager)).Data!;
        var zoneA = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{ground.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, manager)).Data!;
        var zoneE = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{ground.Id}/zones", new { zoneCode = "E", zoneName = "Khu E" }, manager)).Data!;
        (await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zoneA.Id}/slots/bulk", new { count = 2 }, manager)).Status.Should().Be(HttpStatusCode.Created);
        (await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zoneE.Id}/slots/bulk", new { count = 2, slotType = "EV" }, manager)).Status.Should().Be(HttpStatusCode.Created);

        Guid slot1Id, slot2Id, slot3Id, slot4Id;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();
            var lotSlots = await db.ParkingSlots
                .Where(x => x.ParkingLotId == lot.Id)
                .OrderBy(x => x.SlotCode)
                .ToListAsync();

            var s1 = lotSlots.Single(s => s.SlotCode == "G-A01"); // Will have expired ReservedUntil hold -> must revert to Available
            var s2 = lotSlots.Single(s => s.SlotCode == "G-A02"); // Will have live Confirmed booking in [Start, End] -> must become Occupied (Active)
            var s3 = lotSlots.Single(s => s.SlotCode == "G-E01"); // Will have upcoming Confirmed booking -> must become Reserved (Booked)
            var s4 = lotSlots.Single(s => s.SlotCode == "G-E02"); // Will have unexpired Pending hold -> must become Reserved (Booked)

            s1.UpdateStatus(SlotStatus.Reserved, "51A-00001", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-15));
            await db.SaveChangesAsync();

            slot1Id = s1.Id;
            slot2Id = s2.Id;
            slot3Id = s3.Id;
            slot4Id = s4.Id;
        }

        try
        {
            var now = DateTime.UtcNow;
            Factory.BookingSnapshots.SetBookings(
                lot.Id,
                new LiveSlotBookingSnapshot(slot2Id, "Confirmed", now.AddMinutes(-10), now.AddHours(1), now.AddMinutes(-20)),
                new LiveSlotBookingSnapshot(slot3Id, "Confirmed", now.AddHours(2), now.AddHours(4), now.AddMinutes(-5)),
                new LiveSlotBookingSnapshot(slot4Id, "Pending", now.AddMinutes(5), now.AddHours(2), now.AddMinutes(10)));

            Factory.RevenueGateway.SetRevenue(
                lot.Id,
                new DashboardRevenueDto(
                    TotalRevenue: 240_000,
                    MonthlyRevenue: 140_000,
                    DailyRevenue: 80_000,
                    RangeRevenue: 140_000,
                    TotalRefunded: 20_000,
                    TotalTransactions: 3,
                    ByMethod: [new RevenueByMethodDto("Wallet", 160_000, 2), new RevenueByMethodDto("Cash", 80_000, 1)],
                    RecentPayments: [new DashboardPaymentItemDto(Guid.NewGuid(), "TXN-LIVE-1", 100_000, 0, "Wallet", "BookingDeposit", "RES-1", now, "Thanh toán giữ chỗ", "51A-842.19", "ev", "HourlyBooking")]));

            var result = await GetAsync<DashboardData>(Dashboard(lot.Id), manager);
            result.Status.Should().Be(HttpStatusCode.OK, result.Body);
            var d = result.Data!;

            // Slot 1 expired hold -> Available (1), Slot 2 live Confirmed -> Occupied (1), Slots 3 & 4 -> Reserved (2)
            d.Occupancy.Should().Be(new SlotStatsData(4, 1, 2, 1, 0, 75.0));
            d.Floors.Should().ContainSingle(f => f.Available == 1 && f.Occupied == 1 && f.Reserved == 2);
            d.SlotTypes.Should().HaveCount(2)
                .And.Contain(new SlotTypeUsageData("Standard", 2, 1))
                .And.Contain(new SlotTypeUsageData("EV", 2, 2));

            d.Revenue.Should().NotBeNull();
            d.Revenue!.TotalRevenue.Should().Be(240_000);
            d.Revenue.DailyRevenue.Should().Be(80_000);
            d.Revenue.ByMethod.Should().HaveCount(2);
            d.Revenue.RecentPayments.Should().ContainSingle(p =>
                p.TransactionReference == "TXN-LIVE-1"
                && p.VehiclePlate == "51A-842.19"
                && p.VehicleType == "ev"
                && p.TransactionType == "HourlyBooking");
            d.RevenueNote.Should().Be(ParkingLotMessages.RevenueSynced);
        }
        finally
        {
            Factory.BookingSnapshots.Clear();
            Factory.RevenueGateway.Clear();
        }
    }
}
