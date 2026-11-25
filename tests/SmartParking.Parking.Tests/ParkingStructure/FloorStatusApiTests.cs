using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingStructure;

public record FloorStatusChangeData(Guid FloorId, string Status, string? StatusReason, DateTime? StatusChangedAt, int OccupiedCount, int ReservedCount);

/// <summary>Slot of the old /api/v1/slots API (enums as numbers).</summary>
public record LegacySlotData(Guid Id, string SlotCode, Guid FloorId, string Status);

public record FacilityFloorData(int FloorNumber, string Name, int TotalSlots, int AvailableSlots);

public record FacilityData(int TotalCapacity, int AvailableSlots, int OccupiedSlots, int ReservedSlots, int MaintenanceSlots, List<FacilityFloorData> Floors);

/// <summary>Opening a floor / putting a whole floor under maintenance (PATCH .../floors/{floorId}/status).</summary>
[Collection(ParkingApiCollection.Name)]
public class FloorStatusApiTests : ParkingApiTestBase
{
    // Old slots API status numbers
    private const string Available = "Available", Reserved = "Reserved", Occupied = "Occupied", Maintenance = "Maintenance";

    public FloorStatusApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string FloorStatus(Guid lotId, Guid floorId) => $"{ManagerBase}/{lotId}/floors/{floorId}/status";

    private Task<ApiResult<FloorStatusChangeData>> ChangeFloorStatusAsync(Guid lotId, Guid floorId, object body, TestUser? user) =>
        PatchAsync<FloorStatusChangeData>(FloorStatus(lotId, floorId), body, user);

    private Task<ApiResult<LegacySlotData>> PatchSlotStatusAsync(Guid lotId, string code, object status, TestUser? user = null) =>
        PatchAsync<LegacySlotData>($"/api/v1/slots/{code}/status?lotId={lotId}", new { status, plateNumber = "51K99999" }, user ?? NewAdmin());

    /// <summary>A new lot with ground floor "G", zone A and 5 free slots G-A01..G-A05.</summary>
    private async Task<(ParkingLotData Lot, FloorData Floor, ZoneData Zone)> CreateLotWithSlotsAsync(TestUser manager)
    {
        var lot = await CreateOkAsync(manager);
        var floor = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, manager)).Data!;
        var zone = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{floor.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, manager)).Data!;
        var bulk = await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zone.Id}/slots/bulk", new { count = 5 }, manager);
        bulk.Status.Should().Be(HttpStatusCode.Created, bulk.Body);
        return (lot, floor, zone);
    }

    [Fact]
    public async Task ChangeFloorStatus_NeedsTheLotManager()
    {
        var manager = NewManager();
        var (lot, floor, _) = await CreateLotWithSlotsAsync(manager);
        var body = new { status = "Maintenance" };

        (await ChangeFloorStatusAsync(lot.Id, floor.Id, body, null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await ChangeFloorStatusAsync(lot.Id, floor.Id, body, NewManager())).Status.Should().Be(HttpStatusCode.NotFound);
        (await ChangeFloorStatusAsync(lot.Id, floor.Id, body, NewAdmin())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await ChangeFloorStatusAsync(lot.Id, floor.Id, body, NewUser())).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeFloorStatus_Validation()
    {
        var manager = NewManager();
        var (lot, floor, _) = await CreateLotWithSlotsAsync(manager);

        (await ChangeFloorStatusAsync(lot.Id, floor.Id, new { }, manager)).Errors.Should().ContainKey("status");

        var closed = await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "Closed" }, manager);
        closed.Status.Should().Be(HttpStatusCode.BadRequest);
        closed.Errors!["status"].Should().Contain("Trạng thái tầng phải là Open hoặc Maintenance.");

        (await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "1" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "Maintenance", reason = new string('x', 501) }, manager))
            .Errors.Should().ContainKey("reason");

        var same = await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "open" }, manager);
        same.Status.Should().Be(HttpStatusCode.BadRequest);
        same.Message.Should().Be("Tầng đã ở trạng thái này.");

        (await ChangeFloorStatusAsync(lot.Id, Guid.NewGuid(), new { status = "Maintenance" }, manager)).Status.Should().Be(HttpStatusCode.NotFound);
        (await ChangeFloorStatusAsync(Guid.NewGuid(), floor.Id, new { status = "Maintenance" }, manager)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Maintenance_FreeSlotsUnavailableEverywhere_CarsThereCanLeave_ReopenRestores()
    {
        var manager = NewManager();
        var (lot, floor, zone) = await CreateLotWithSlotsAsync(manager);
        (await PatchSlotStatusAsync(lot.Id, "G-A01", Occupied)).Status.Should().Be(HttpStatusCode.OK);
        (await PatchSlotStatusAsync(lot.Id, "G-A02", Reserved)).Status.Should().Be(HttpStatusCode.OK);

        // Put the floor under maintenance: allowed with cars on it, the manager is told how many
        var change = await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "maintenance", reason = "  Sơn lại vạch kẻ  " }, manager);
        change.Status.Should().Be(HttpStatusCode.OK, change.Body);
        change.Message.Should().Be("Đã chuyển tầng sang bảo trì. Tầng còn 1 xe đang đỗ và 1 ô đã đặt trước: các xe này vẫn ra vào bình thường.");
        change.Data!.OccupiedCount.Should().Be(1);
        change.Data.ReservedCount.Should().Be(1);
        change.Data.Status.Should().Be("Maintenance");
        change.Data.StatusReason.Should().Be("Sơn lại vạch kẻ");
        change.Data.StatusChangedAt.Should().NotBeNull();
        change.Data.FloorId.Should().Be(floor.Id);
        change.Body.Should().NotContain("\"floor\":", "the response is flat");

        var floors = (await GetAsync<List<FloorData>>($"{ManagerBase}/{lot.Id}/floors")).Data!;
        floors.Single().Status.Should().Be("Maintenance");

        // Lot statistics: the 3 free slots count as maintenance
        var stats = (await GetAsync<ParkingLotData>(ManagerItemUrl(lot.Id), manager)).Data!;
        stats.Slots.Should().Be(new SlotStatsData(5, 0, 1, 1, 3, 40.0));
        (await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Id == lot.Id).Select(l => new { l.CreatedBy, l.UpdatedBy, l.ManagerId }).SingleAsync())).UpdatedBy.Should().Be(manager.UserId);

        // Old slots API and facility-info (2D / 3D maps) show the free slots as maintenance
        var legacy = (await GetAsync<List<LegacySlotData>>($"/api/v1/slots?lotId={lot.Id}")).Data!;
        legacy.Select(s => (s.SlotCode, s.Status)).Should().Equal(
            ("G-A01", Occupied), ("G-A02", Reserved), ("G-A03", Maintenance), ("G-A04", Maintenance), ("G-A05", Maintenance));

        var facility = (await GetAsync<FacilityData>($"/api/v1/slots/facility-info?lotId={lot.Id}")).Data!;
        facility.AvailableSlots.Should().Be(0);
        facility.MaintenanceSlots.Should().Be(3);
        facility.Floors.Single().AvailableSlots.Should().Be(0);

        // The manager structure tab keeps each slot's own status
        var managerSlots = (await GetAsync<List<SlotData>>($"{ManagerBase}/{lot.Id}/zones/{zone.Id}/slots", manager)).Data!;
        managerSlots.Count(s => s.Status == "Available").Should().Be(3);

        // No new car or booking on the floor
        var newCar = await PatchSlotStatusAsync(lot.Id, "G-A03", Occupied);
        newCar.Status.Should().Be(HttpStatusCode.BadRequest);
        newCar.Message.Should().Be("Tầng trệt đang bảo trì, không nhận xe hoặc đặt chỗ mới. Vui lòng chọn ô ở tầng khác.");
        (await PatchSlotStatusAsync(lot.Id, "G-A04", Reserved)).Status.Should().Be(HttpStatusCode.BadRequest);

        // A booked car still arrives, a parked car still leaves (its slot then shows as maintenance)
        (await PatchSlotStatusAsync(lot.Id, "G-A02", Occupied)).Status.Should().Be(HttpStatusCode.OK);
        var leave = await PatchSlotStatusAsync(lot.Id, "G-A01", Available);
        leave.Status.Should().Be(HttpStatusCode.OK, leave.Body);
        leave.Data!.Status.Should().Be(Maintenance);

        // Reopen: free slots are available again
        var reopen = await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "Open" }, manager);
        reopen.Status.Should().Be(HttpStatusCode.OK, reopen.Body);
        reopen.Message.Should().Be("Đã mở lại tầng.");
        reopen.Data!.Status.Should().Be("Open");
        reopen.Data.StatusReason.Should().BeNull();

        (await GetLotAsync(lot.Id)).Data!.Slots.Should().Be(new SlotStatsData(5, 4, 0, 1, 0, 20.0));
        (await PatchSlotStatusAsync(lot.Id, "G-A03", Occupied)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Maintenance_EmptyFloor_PlainMessage_OtherFloorsUntouched()
    {
        var manager = NewManager();
        var (lot, floor, _) = await CreateLotWithSlotsAsync(manager);
        var first = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 1, name = "Tầng 1" }, manager)).Data!;
        var zoneB = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{first.Id}/zones", new { zoneCode = "B", zoneName = "Khu B" }, manager)).Data!;
        await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zoneB.Id}/slots/bulk", new { count = 2 }, manager);

        var change = await ChangeFloorStatusAsync(lot.Id, floor.Id, new { status = "Maintenance" }, manager);
        change.Message.Should().Be("Đã chuyển tầng sang bảo trì.");
        change.Data!.StatusReason.Should().BeNull();

        (await GetLotAsync(lot.Id)).Data!.Slots.Should().Be(new SlotStatsData(7, 2, 0, 0, 5, 0.0));
        (await PatchSlotStatusAsync(lot.Id, "1-B01", Occupied)).Status.Should().Be(HttpStatusCode.OK);
    }
}
