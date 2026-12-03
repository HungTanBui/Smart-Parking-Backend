using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.Shared;

namespace SmartParking.Parking.Tests.ParkingStructure;

public record FloorData(Guid Id, Guid ParkingLotId, int FloorNumber, string Name, string ShortName, string SlotPrefix, float Elevation, bool IsRooftop, int ZoneCount, int SlotCount,
    string Status = "Open", string? StatusReason = null, DateTime? StatusChangedAt = null);

public record ZoneData(Guid Id, Guid ParkingLotId, Guid FloorId, string ZoneCode, string ZoneName, string? Description, int SlotCount);

public record SlotData(Guid Id, Guid ParkingLotId, Guid FloorId, Guid ZoneId, string ZoneCode, string SlotCode, int SlotNumber,
    string Status, string? PendingStatus, string SlotType, bool IsNearElevator, int? Row, int? Col, string? Orientation, float Width, float Height,
    float PositionX, float PositionY, float PositionZ, float RotationY);

public record BulkData(List<SlotData> Slots, int TotalCapacity);

public record BatchUpdateData(int UpdatedCount, int SafetySwitchArmedCount, List<SlotData> Slots);

public record FloorLayoutSaveData(Guid FloorId, int SyncedSlotCount);

/// <summary>Integration tests for floors / zones / slots (TASK_PARKING_LOT_CRUD, đợt 2).</summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingStructureApiTests : ParkingApiTestBase
{
    public ParkingStructureApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string Floors(Guid lotId) => $"{ManagerBase}/{lotId}/floors";
    private static string Floor(Guid lotId, Guid floorId) => $"{ManagerBase}/{lotId}/floors/{floorId}";
    private static string FloorLayout(Guid lotId, Guid floorId) => $"{ManagerBase}/{lotId}/floors/{floorId}/layout";
    private static string Zones(Guid lotId, Guid floorId) => $"{ManagerBase}/{lotId}/floors/{floorId}/zones";
    private static string Zone(Guid lotId, Guid zoneId) => $"{ManagerBase}/{lotId}/zones/{zoneId}";
    private static string ZoneSlots(Guid lotId, Guid zoneId) => $"{ManagerBase}/{lotId}/zones/{zoneId}/slots";
    private static string Bulk(Guid lotId, Guid zoneId) => $"{ManagerBase}/{lotId}/zones/{zoneId}/slots/bulk";
    private static string Slot(Guid lotId, Guid slotId) => $"{ManagerBase}/{lotId}/slots/{slotId}";
    private static string SlotsBatch(Guid lotId) => $"{ManagerBase}/{lotId}/slots/batch";

    private Task<Guid> SeedLotIdAsync() =>
        Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Code == ParkingDataSeeder.SeedLotCode).Select(l => l.Id).SingleAsync());

    private async Task<FloorData> CreateFloorOkAsync(TestUser manager, Guid lotId, int number, string? slotPrefix = null)
    {
        var r = await PostAsync<FloorData>(Floors(lotId), new { floorNumber = number, name = $"Tầng {number}", slotPrefix }, manager);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return r.Data!;
    }

    private async Task<ZoneData> CreateZoneOkAsync(TestUser manager, Guid lotId, Guid floorId, string code)
    {
        var r = await PostAsync<ZoneData>(Zones(lotId, floorId), new { zoneCode = code, zoneName = $"Khu {code}" }, manager);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return r.Data!;
    }

    private async Task<BulkData> BulkOkAsync(TestUser manager, Guid lotId, Guid zoneId, int count, int? startNumber = null, string? slotType = null)
    {
        var r = await PostAsync<BulkData>(Bulk(lotId, zoneId), new { count, startNumber, slotType }, manager);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return r.Data!;
    }

    private Task<ApiResult<object>> PatchSlotStatusAsync(string code, int status, Guid? lotId = null, TestUser? user = null) =>
        PatchAsync<object>($"/api/v1/slots/{code}/status" + (lotId.HasValue ? $"?lotId={lotId}" : ""), new { status, plateNumber = "51K99999" }, user ?? NewAdmin());

    // ── Permissions ─────────────────────────────────────────────────────

    [Fact]
    public async Task Permissions_ReadIsPublic_WriteNeedsTheLotManager()
    {
        var seedId = await SeedLotIdAsync();

        var floors = await GetAsync<List<FloorData>>(Floors(seedId));
        floors.Status.Should().Be(HttpStatusCode.OK);
        floors.Data!.Select(f => f.FloorNumber).Should().Equal(0, 1, 2, 3);
        floors.Data!.Sum(f => f.SlotCount).Should().Be(ParkingDataSeeder.SeedSlotCount);
        floors.Data.Should().OnlyContain(f => f.ZoneCount == 6);

        var anyZone = (await GetAsync<List<ZoneData>>(Zones(seedId, floors.Data[0].Id))).Data!.First();
        (await GetAsync<List<SlotData>>(ZoneSlots(seedId, anyZone.Id))).Data!.Should().OnlyContain(s => s.SlotCode.StartsWith("A"));

        (await PostAsync<object>(Floors(seedId), new { floorNumber = 9, name = "x" }, null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        // A manager who does not run this lot does not even see it
        (await PostAsync<object>(Floors(seedId), new { floorNumber = 9, name = "x" }, NewManager())).Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync<object>(Floors(seedId), new { floorNumber = 9, name = "x" }, NewAdmin())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>(Bulk(seedId, anyZone.Id), new { count = 1 }, NewUser())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await DeleteAsync<object>(Zone(seedId, anyZone.Id), null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PutAsync<object>(Slot(seedId, Guid.NewGuid()), new { slotType = "EV" }, NewUser("Staff"))).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeactivatedLot_StructureHiddenFromPublic_VisibleToItsManager()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await CreateFloorOkAsync(manager, lot.Id, 0);
        await PostAsync<object>(DeactivateUrl(lot.Id), null, NewAdmin());

        (await GetAsync<List<FloorData>>(Floors(lot.Id))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<List<FloorData>>(Floors(lot.Id), manager)).Data!.Should().HaveCount(1);
    }

    // ── Floors ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Floors_Crud_DefaultsLikeSeed_UniqueNumber_TotalFloors()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var ground = await CreateFloorOkAsync(manager, lot.Id, 0);
        ground.SlotPrefix.Should().Be("G");
        ground.ShortName.Should().Be("G");
        ground.Elevation.Should().Be(0f);

        var basement = await CreateFloorOkAsync(manager, lot.Id, -1);
        basement.SlotPrefix.Should().Be("B1");
        basement.Elevation.Should().BeApproximately(-3.8f, 0.001f);

        var first = await CreateFloorOkAsync(manager, lot.Id, 1);
        first.SlotPrefix.Should().Be("1");
        first.ShortName.Should().Be("F1");

        var dup = await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 1, name = "Trùng" }, manager);
        dup.Status.Should().Be(HttpStatusCode.BadRequest);
        dup.Message.Should().Be("Bãi đỗ đã có tầng số này.");

        (await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 300, name = "Cao" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 5, name = "" }, manager)).Errors.Should().ContainKey("name");
        (await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 5, name = "T5", slotPrefix = "tầng" }, manager)).Errors.Should().ContainKey("slotPrefix");

        var put = await PutAsync<FloorData>(Floor(lot.Id, first.Id), new { floorNumber = 2, name = "Tầng hai", isRooftop = true }, manager);
        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.FloorNumber.Should().Be(2);
        put.Data.SlotPrefix.Should().Be("1", "the slot prefix never changes");
        put.Data.IsRooftop.Should().BeTrue();
        (await PutAsync<FloorData>(Floor(lot.Id, first.Id), new { floorNumber = 0, name = "x" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);

        var detail = (await GetLotAsync(lot.Id)).Data!;
        detail.TotalFloors.Should().Be(3);
        detail.UpdatedBy.Should().BeNull("audit hidden for anonymous");

        (await GetAsync<List<FloorData>>(Floors(lot.Id))).Data!.Select(f => f.FloorNumber).Should().Equal(-1, 0, 2);
        (await GetAsync<FloorData>(Floor(lot.Id, Guid.NewGuid()))).Status.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Zones ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Zones_Crud_CodeUniqueInLot()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0, slotPrefix: "");
        var f1 = await CreateFloorOkAsync(manager, lot.Id, 1);

        var a = await CreateZoneOkAsync(manager, lot.Id, g.Id, "a");
        a.ZoneCode.Should().Be("A");

        var dup = await PostAsync<ZoneData>(Zones(lot.Id, f1.Id), new { zoneCode = "A", zoneName = "Khu A tầng 1" }, manager);
        dup.Status.Should().Be(HttpStatusCode.BadRequest, "zone codes are unique in the whole lot");
        dup.Message.Should().Be("Mã khu đã tồn tại trong bãi đỗ.");

        (await PostAsync<ZoneData>(Zones(lot.Id, g.Id), new { zoneCode = "Á", zoneName = "x" }, manager)).Errors.Should().ContainKey("zoneCode");
        (await PostAsync<ZoneData>(Zones(lot.Id, g.Id), new { zoneCode = "TOOLONG", zoneName = "x" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<ZoneData>(Zones(lot.Id, Guid.NewGuid()), new { zoneCode = "B", zoneName = "x" }, manager)).Status.Should().Be(HttpStatusCode.NotFound);

        var put = await PutAsync<ZoneData>(Zone(lot.Id, a.Id), new { zoneName = "Khu A mới", description = "Gần cửa" }, manager);
        put.Status.Should().Be(HttpStatusCode.OK);
        put.Data!.ZoneName.Should().Be("Khu A mới");
        put.Data.ZoneCode.Should().Be("A");

        (await GetAsync<List<ZoneData>>(Zones(lot.Id, g.Id))).Data!.Should().ContainSingle(z => z.Id == a.Id && z.Description == "Gần cửa");
        (await GetAsync<ZoneData>(Zone(lot.Id, a.Id))).Status.Should().Be(HttpStatusCode.OK);
    }

    // ── Slots: bulk create, codes, capacity ─────────────────────────────

    [Fact]
    public async Task Bulk_GeneratesSeedFormatCodes_Continues_RejectsTaken_UpdatesCapacity()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0);
        var a = await CreateZoneOkAsync(manager, lot.Id, g.Id, "A");

        var first = await BulkOkAsync(manager, lot.Id, a.Id, 12);
        first.Slots.Select(s => s.SlotCode).Should().Equal(Enumerable.Range(1, 12).Select(n => $"G-A{n:D2}"));
        first.Slots.Select(s => s.SlotNumber).Should().Equal(Enumerable.Range(1, 12));
        first.Slots.Should().OnlyContain(s => s.Status == "Available" && s.SlotType == "Standard");
        first.TotalCapacity.Should().Be(12);

        var ev = await BulkOkAsync(manager, lot.Id, a.Id, 3, slotType: "ev");
        ev.Slots.Select(s => s.SlotCode).Should().Equal("G-A13", "G-A14", "G-A15");
        ev.Slots.Should().OnlyContain(s => s.SlotType == "EV");
        ev.TotalCapacity.Should().Be(15);

        var taken = await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 3, startNumber = 14 }, manager);
        taken.Status.Should().Be(HttpStatusCode.BadRequest);
        taken.Message.Should().Contain("G-A14").And.Contain("G-A15");

        var later = await BulkOkAsync(manager, lot.Id, a.Id, 2, startNumber: 100);
        later.Slots.Select(s => s.SlotCode).Should().Equal("G-A100", "G-A101");

        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 201 }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 0 }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 5, startNumber = 998 }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 1, slotType = "Truck" }, manager)).Errors.Should().ContainKey("slotType");
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 1, slotType = "3" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);

        var detail = (await GetLotAsync(lot.Id)).Data!;
        detail.Slots.Total.Should().Be(17);
        detail.Slots.Available.Should().Be(17);
        (await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Id == lot.Id).Select(l => l.TotalCapacity).SingleAsync())).Should().Be(17);

        var zoneSlots = await GetAsync<List<SlotData>>(ZoneSlots(lot.Id, a.Id));
        zoneSlots.Data!.Should().HaveCount(17);
        zoneSlots.Body.Should().Contain("\"status\":\"Available\"", "the new API returns enums as strings");
        var item = JsonDocument.Parse(zoneSlots.Body).RootElement.GetProperty("data")[0];
        item.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["id", "zoneId", "slotCode", "slotNumber", "status", "slotType", "isNearElevator"], "the zone slot list only carries what the structure tab shows");
    }

    // Layout fields are only saved here; slot management responses no longer echo them
    private static readonly string[] LayoutFields =
        ["row", "col", "orientation", "width", "height", "positionX", "positionY", "positionZ", "rotationY"];

    private Task<(float PositionX, float PositionZ)> StoredPositionAsync(Guid slotId) =>
        Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slotId).Select(s => ValueTuple.Create(s.PositionX, s.PositionZ)).SingleAsync());

    [Fact]
    public async Task UpdateSlot_ChangesTypeElevatorAndOptionalPosition()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0);
        var a = await CreateZoneOkAsync(manager, lot.Id, g.Id, "A");
        var slot = (await BulkOkAsync(manager, lot.Id, a.Id, 1)).Slots[0];

        var put = await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "EV", isNearElevator = true, positionX = 12.5f, rotationY = 3.14f }, manager);
        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.SlotType.Should().Be("EV");
        put.Data.IsNearElevator.Should().BeTrue();
        ResponseShapeTests.AssertFields(JsonDocument.Parse(put.Body).RootElement.GetProperty("data"), LayoutFields, ["slotCode", "status", "pendingStatus"]);
        (await StoredPositionAsync(slot.Id)).Should().Be((12.5f, 0f), "omitted coordinates keep their value");

        // The numeric value stays what the 3D viewer reads (EV = 3)
        var storedEv = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slot.Id).Select(s => s.SlotType).SingleAsync());
        storedEv.Should().Be(SlotType.EV);
        ((byte)storedEv).Should().Be(3);

        var again = await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "Standard", isNearElevator = false }, manager);
        again.Status.Should().Be(HttpStatusCode.OK, again.Body);
        (await StoredPositionAsync(slot.Id)).PositionX.Should().Be(12.5f);
        again.Data!.SlotType.Should().Be("Standard");

        (await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "", isNearElevator = false }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "VIP", isNearElevator = false }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "Handicap", isNearElevator = false }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "EV", positionX = 1e9f }, manager)).Errors.Should().ContainKey("positionX");
        (await PutAsync<SlotData>(Slot(lot.Id, Guid.NewGuid()), new { slotType = "EV" }, manager)).Status.Should().Be(HttpStatusCode.NotFound);

        var stored = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slot.Id).Select(s => s.SlotType).SingleAsync());
        stored.Should().Be(SlotType.Standard);
        ((byte)stored).Should().Be(0);
    }

    [Fact]
    public async Task BatchUpdateSlots_ArmsSafetySwitchForOccupied_AndAutoTransitionsWhenReleased()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0);
        var a = await CreateZoneOkAsync(manager, lot.Id, g.Id, "A");
        var slots = (await BulkOkAsync(manager, lot.Id, a.Id, 3)).Slots;

        var occupiedSlot = slots[0];
        var availableSlot = slots[1];
        var thirdSlot = slots[2];

        // Mark first slot as Occupied
        (await PatchSlotStatusAsync(occupiedSlot.SlotCode, (int)SlotStatus.Occupied, lot.Id)).Status.Should().Be(HttpStatusCode.OK);

        // Batch update all 3 slots to EV + Maintenance with Safety Switch enabled
        var batch = await PatchAsync<BatchUpdateData>(
            SlotsBatch(lot.Id),
            new
            {
                slotIds = new[] { occupiedSlot.Id, availableSlot.Id, thirdSlot.Id },
                slotType = "EV",
                status = "Maintenance",
                applySafetySwitch = true
            },
            manager);

        batch.Status.Should().Be(HttpStatusCode.OK, batch.Body);
        batch.Body.Should().NotContain("updatedCount", "the count is only in the message");
        batch.Data!.SafetySwitchArmedCount.Should().Be(1);

        var updatedOccupied = batch.Data.Slots.Single(s => s.Id == occupiedSlot.Id);
        updatedOccupied.Status.Should().Be("Occupied");
        updatedOccupied.PendingStatus.Should().Be("Maintenance");
        updatedOccupied.SlotType.Should().Be("EV");

        var updatedAvailable = batch.Data.Slots.Single(s => s.Id == availableSlot.Id);
        updatedAvailable.Status.Should().Be("Maintenance");
        updatedAvailable.PendingStatus.Should().BeNull();
        updatedAvailable.SlotType.Should().Be("EV");

        // Now when the vehicle exits (status updated to Available = 0, tested using slot ID Guid as frontend does)
        var admin = NewAdmin();
        var exitResponse = await PatchAsync<object>(
            $"/api/v1/slots/{occupiedSlot.Id}/status?lotId={lot.Id}",
            new { status = (int)SlotStatus.Available },
            manager);
        exitResponse.Status.Should().Be(HttpStatusCode.OK, exitResponse.Body);

        // Verify Safety Switch automatically transitioned the slot to Maintenance and cleared PendingStatus
        var afterRelease = (await GetAsync<SlotData>(Slot(lot.Id, occupiedSlot.Id))).Data!;
        afterRelease.Status.Should().Be("Maintenance");
        afterRelease.PendingStatus.Should().BeNull();
    }

    [Fact]
    public async Task SaveFloorLayout_Updates2DAnd3DCoordinates_SupportsSlotsAndSpotsPayloads()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0);
        var a = await CreateZoneOkAsync(manager, lot.Id, g.Id, "A");
        var slots = (await BulkOkAsync(manager, lot.Id, a.Id, 2)).Slots;

        // 1. PUT with "slots" (API spec format)
        var putLayout = await PutAsync<FloorLayoutSaveData>(
            FloorLayout(lot.Id, g.Id),
            new
            {
                slots = new[]
                {
                    new
                    {
                        id = slots[0].Id,
                        slotType = "EV",
                        isNearElevator = true,
                        row = 1,
                        col = 2,
                        orientation = "horizontal",
                        width = 2.8f,
                        height = 5.2f,
                        positionX = -10.5f,
                        positionY = 0f,
                        positionZ = 4.2f,
                        rotationY = 1.57f
                    }
                }
            },
            manager);

        putLayout.Status.Should().Be(HttpStatusCode.OK, putLayout.Body);
        putLayout.Body.Should().NotContain("floorId", "the floor id is in the path");
        putLayout.Data!.SyncedSlotCount.Should().Be(1);

        // 2. POST with "spots" (frontend parking-lot.service.ts format)
        var postLayout = await PostAsync<FloorLayoutSaveData>(
            FloorLayout(lot.Id, g.Id),
            new
            {
                spots = new[]
                {
                    new
                    {
                        id = slots[1].Id,
                        type = "Standard",
                        row = 3,
                        col = 4,
                        orientation = "vertical",
                        width = 1.2f,
                        height = 2.5f,
                        positionX = 5.0f,
                        positionY = 0f,
                        positionZ = -3.0f,
                        rotationY = 0f
                    }
                }
            },
            manager);

        postLayout.Status.Should().Be(HttpStatusCode.OK, postLayout.Body);
        postLayout.Data!.SyncedSlotCount.Should().Be(1);

        var fetched = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.ZoneId == a.Id).ToListAsync());
        var s0 = fetched.Single(s => s.Id == slots[0].Id);
        s0.SlotType.ToString().Should().Be("EV");
        s0.IsNearElevator.Should().BeTrue();
        s0.Row.Should().Be(1);
        s0.Col.Should().Be(2);
        s0.Orientation.Should().Be("horizontal");
        s0.Width.Should().BeApproximately(2.8f, 0.01f);
        s0.Height.Should().BeApproximately(5.2f, 0.01f);
        s0.PositionX.Should().BeApproximately(-10.5f, 0.01f);

        var s1 = fetched.Single(s => s.Id == slots[1].Id);
        s1.SlotType.ToString().Should().Be("Standard");
        s1.Row.Should().Be(3);
        s1.Col.Should().Be(4);
        s1.Width.Should().BeApproximately(1.2f, 0.01f);
        s1.Height.Should().BeApproximately(2.5f, 0.01f);
    }

    // ── Soft delete ─────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteSlot_IsSoft_BlockedWhenOccupiedOrReserved_KeepsHistory_CodeNotReused()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0, slotPrefix: "X9");
        var z = await CreateZoneOkAsync(manager, lot.Id, g.Id, "Q" + Random.Shared.Next(1000, 9999));
        var slots = (await BulkOkAsync(manager, lot.Id, z.Id, 3)).Slots;
        var target = slots[2];

        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Occupied, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        var occupied = await DeleteAsync<object>(Slot(lot.Id, target.Id), manager);
        occupied.Status.Should().Be(HttpStatusCode.BadRequest);
        occupied.Message.Should().Be("Không thể xóa ô đang có xe đỗ hoặc đã được đặt trước.");

        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Reserved, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync<object>(Slot(lot.Id, target.Id), manager)).Status.Should().Be(HttpStatusCode.BadRequest);

        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Available, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync<object>(Slot(lot.Id, target.Id), manager)).Status.Should().Be(HttpStatusCode.OK);

        // Hidden everywhere
        (await GetAsync<SlotData>(Slot(lot.Id, target.Id))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<List<SlotData>>(ZoneSlots(lot.Id, z.Id))).Data!.Select(s => s.Id).Should().NotContain(target.Id);
        (await GetLotAsync(lot.Id)).Data!.Slots.Total.Should().Be(2);
        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Occupied, lot.Id)).Status.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetStringAsync($"/api/v1/slots?lotId={lot.Id}")).Should().NotContain(target.SlotCode);
        (await Client.GetStringAsync($"/api/v1/slots/facility-info?lotId={lot.Id}")).Should().Contain("\"totalCapacity\":2");

        // Kept in the database with its history (3 status changes)
        var (isActive, deletedBy, history) = await Factory.WithDbAsync(async db =>
        {
            var s = await db.ParkingSlots.IgnoreQueryFilters().SingleAsync(x => x.Id == target.Id);
            return (s.IsActive, s.DeletedBy, await db.SlotStatusHistories.CountAsync(h => h.SlotId == target.Id));
        });
        isActive.Should().BeFalse();
        deletedBy.Should().Be(manager.UserId);
        history.Should().Be(3);

        // Numbering continues after the deleted code instead of reusing it
        var next = await BulkOkAsync(manager, lot.Id, z.Id, 1);
        next.Slots[0].SlotNumber.Should().Be(4);
        (await DeleteAsync<object>(Slot(lot.Id, target.Id), manager)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteZoneAndFloor_OnlyWithoutActiveSlots_ThenCodesCanBeReusedForNewZones()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0);
        var a = await CreateZoneOkAsync(manager, lot.Id, g.Id, "A");
        var slots = (await BulkOkAsync(manager, lot.Id, a.Id, 2)).Slots;

        var zoneBlocked = await DeleteAsync<object>(Zone(lot.Id, a.Id), manager);
        zoneBlocked.Status.Should().Be(HttpStatusCode.BadRequest);
        zoneBlocked.Message.Should().Be("Không thể xóa khu còn ô đỗ đang hoạt động. Hãy xóa các ô trong khu trước.");
        var floorBlocked = await DeleteAsync<object>(Floor(lot.Id, g.Id), manager);
        floorBlocked.Status.Should().Be(HttpStatusCode.BadRequest);
        floorBlocked.Message.Should().Be("Không thể xóa tầng còn ô đỗ đang hoạt động. Hãy xóa các ô trong tầng trước.");

        foreach (var s in slots)
        {
            (await DeleteAsync<object>(Slot(lot.Id, s.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
        }

        (await DeleteAsync<object>(Floor(lot.Id, g.Id), manager)).Status.Should().Be(HttpStatusCode.OK, "a floor without active slots can be deleted with its zones");
        (await GetAsync<ZoneData>(Zone(lot.Id, a.Id))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<List<FloorData>>(Floors(lot.Id))).Data!.Should().BeEmpty();
        (await GetLotAsync(lot.Id)).Data!.TotalFloors.Should().Be(0);

        // Number 0 and code A are free again; new slots skip the codes kept by deleted slots
        var g2 = await CreateFloorOkAsync(manager, lot.Id, 0);
        var a2 = await CreateZoneOkAsync(manager, lot.Id, g2.Id, "A");
        (await BulkOkAsync(manager, lot.Id, a2.Id, 1)).Slots[0].SlotCode.Should().Be("G-A03");

        var b = await CreateZoneOkAsync(manager, lot.Id, g2.Id, "B");
        (await DeleteAsync<object>(Zone(lot.Id, b.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
        (await GetAsync<List<ZoneData>>(Zones(lot.Id, g2.Id))).Data!.Select(z => z.ZoneCode).Should().Equal("A");
    }

    // ── Old slots API with several lots ─────────────────────────────────

    [Fact]
    public async Task OldSlotsApi_DefaultsToSeedLot_LotIdSelectsLot_AmbiguousCodeNeedsLotId()
    {
        var manager = NewManager();
        var seedId = await SeedLotIdAsync();
        var lot = await CreateOkAsync(manager);
        var g = await CreateFloorOkAsync(manager, lot.Id, 0);
        var zoneCode = "Z" + Random.Shared.Next(100, 999);
        var z = await CreateZoneOkAsync(manager, lot.Id, g.Id, zoneCode);
        await BulkOkAsync(manager, lot.Id, z.Id, 4);

        // Without lotId: still only the seeded 3D lot
        using (var doc = JsonDocument.Parse(await Client.GetStringAsync("/api/v1/slots")))
        {
            doc.RootElement.GetProperty("data").GetArrayLength().Should().Be(ParkingDataSeeder.SeedSlotCount);
        }

        using (var doc = JsonDocument.Parse(await Client.GetStringAsync("/api/v1/slots/facility-info")))
        {
            doc.RootElement.GetProperty("data").GetProperty("code").GetString().Should().Be(ParkingDataSeeder.SeedLotCode);
        }

        // With lotId: that lot
        using (var doc = JsonDocument.Parse(await Client.GetStringAsync($"/api/v1/slots?lotId={lot.Id}")))
        {
            var data = doc.RootElement.GetProperty("data");
            data.GetArrayLength().Should().Be(4);
            data[0].GetProperty("slotCode").GetString().Should().Be($"G-{zoneCode}01");
            data[0].GetProperty("status").ValueKind.Should().Be(JsonValueKind.String);
        }

        (await Client.GetStringAsync($"/api/v1/slots/floor-number/0?lotId={lot.Id}")).Should().Contain($"G-{zoneCode}04");
        using (var doc = JsonDocument.Parse(await Client.GetStringAsync($"/api/v1/slots/facility-info?lotId={lot.Id}")))
        {
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("id").GetGuid().Should().Be(lot.Id);
            data.GetProperty("totalCapacity").GetInt32().Should().Be(4);
            data.GetProperty("floors").GetArrayLength().Should().Be(1);
        }

        (await Client.GetAsync($"/api/v1/slots/facility-info?lotId={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A code that exists in two lots needs lotId
        var shared = await CreateZoneOkAsync(manager, lot.Id, g.Id, "A");
        var copy = (await BulkOkAsync(manager, lot.Id, shared.Id, 1)).Slots.Single();
        copy.SlotCode.Should().Be("G-A01");

        var lot2 = await CreateOkAsync(manager);
        var g2 = await CreateFloorOkAsync(manager, lot2.Id, 0);
        var shared2 = await CreateZoneOkAsync(manager, lot2.Id, g2.Id, "A");
        var copy2 = (await BulkOkAsync(manager, lot2.Id, shared2.Id, 1)).Slots.Single();
        copy2.SlotCode.Should().Be("G-A01");

        try
        {
            var ambiguous = await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Maintenance);
            ambiguous.Status.Should().Be(HttpStatusCode.BadRequest);
            ambiguous.Message.Should().Be("Mã ô G-A01 có ở nhiều bãi đỗ. Vui lòng truyền lotId.");

            (await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Maintenance, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
            (await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == copy.Id).Select(s => s.Status).SingleAsync()))
                .Should().Be(SlotStatus.Maintenance);

            var lot2Status = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == copy2.Id).Select(s => s.Status).SingleAsync());
            lot2Status.Should().NotBe(SlotStatus.Maintenance, "only the slot of the given lot changed");

            (await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Available, lot2.Id)).Status.Should().Be(HttpStatusCode.OK, "with lotId the slot is always reachable");
        }
        finally
        {
            await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Available, lot.Id);
            (await DeleteAsync<object>(Slot(lot.Id, copy.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
            (await DeleteAsync<object>(Slot(lot2.Id, copy2.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
        }
    }
}
