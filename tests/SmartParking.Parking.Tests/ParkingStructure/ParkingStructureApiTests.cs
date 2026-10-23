using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingStructure;

public record FloorData(Guid Id, Guid ParkingLotId, int FloorNumber, string Name, string ShortName, string SlotPrefix, float Elevation, bool IsRooftop, int ZoneCount, int SlotCount,
    string Status = "Open", string? StatusReason = null, DateTime? StatusChangedAt = null);

public record ZoneData(Guid Id, Guid ParkingLotId, Guid FloorId, string ZoneCode, string ZoneName, string? Description, int SlotCount);

public record SlotData(Guid Id, Guid ParkingLotId, Guid FloorId, Guid ZoneId, string ZoneCode, string SlotCode, int SlotNumber,
    string Status, string SlotType, bool IsNearElevator, float PositionX, float PositionY, float PositionZ, float RotationY);

public record BulkData(List<SlotData> Slots, int TotalCapacity);

/// <summary>Integration tests for floors / zones / slots (TASK_PARKING_LOT_CRUD, đợt 2).</summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingStructureApiTests : ParkingApiTestBase
{
    public ParkingStructureApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string Floors(Guid lotId) => $"{Base}/{lotId}/floors";
    private static string Floor(Guid lotId, Guid floorId) => $"{Base}/{lotId}/floors/{floorId}";
    private static string Zones(Guid lotId, Guid floorId) => $"{Base}/{lotId}/floors/{floorId}/zones";
    private static string Zone(Guid lotId, Guid zoneId) => $"{Base}/{lotId}/zones/{zoneId}";
    private static string ZoneSlots(Guid lotId, Guid zoneId) => $"{Base}/{lotId}/zones/{zoneId}/slots";
    private static string Bulk(Guid lotId, Guid zoneId) => $"{Base}/{lotId}/zones/{zoneId}/slots/bulk";
    private static string Slot(Guid lotId, Guid slotId) => $"{Base}/{lotId}/slots/{slotId}";

    private Task<Guid> SeedLotIdAsync() =>
        Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Code == ParkingDataSeeder.SeedLotCode).Select(l => l.Id).SingleAsync());

    private async Task<FloorData> CreateFloorOkAsync(TestUser admin, Guid lotId, int number, string? slotPrefix = null)
    {
        var r = await PostAsync<FloorData>(Floors(lotId), new { floorNumber = number, name = $"Tầng {number}", slotPrefix }, admin);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return r.Data!;
    }

    private async Task<ZoneData> CreateZoneOkAsync(TestUser admin, Guid lotId, Guid floorId, string code)
    {
        var r = await PostAsync<ZoneData>(Zones(lotId, floorId), new { zoneCode = code, zoneName = $"Khu {code}" }, admin);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return r.Data!;
    }

    private async Task<BulkData> BulkOkAsync(TestUser admin, Guid lotId, Guid zoneId, int count, int? startNumber = null, string? slotType = null)
    {
        var r = await PostAsync<BulkData>(Bulk(lotId, zoneId), new { count, startNumber, slotType }, admin);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return r.Data!;
    }

    private Task<ApiResult<object>> PatchSlotStatusAsync(string code, int status, Guid? lotId = null) =>
        PatchAsync<object>($"/api/v1/slots/{code}/status" + (lotId.HasValue ? $"?lotId={lotId}" : ""), new { status, plateNumber = "51K99999" }, null);

    // ── Permissions ─────────────────────────────────────────────────────

    [Fact]
    public async Task Permissions_ReadIsPublic_WriteNeedsAdmin()
    {
        var seedId = await SeedLotIdAsync();

        var floors = await GetAsync<List<FloorData>>(Floors(seedId));
        floors.Status.Should().Be(HttpStatusCode.OK);
        floors.Data!.Select(f => f.FloorNumber).Should().Equal(0, 1, 2, 3);
        floors.Data!.Sum(f => f.SlotCount).Should().Be(ParkingDataSeeder.SeedSlotCount);
        floors.Data.Should().OnlyContain(f => f.ZoneCount == 6);

        var anyZone = (await GetAsync<List<ZoneData>>(Zones(seedId, floors.Data[0].Id))).Data!.First();
        (await GetAsync<List<SlotData>>(ZoneSlots(seedId, anyZone.Id))).Data!.Should().OnlyContain(s => s.SlotCode.StartsWith("G-"));

        (await PostAsync<object>(Floors(seedId), new { floorNumber = 9, name = "x" }, null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PostAsync<object>(Floors(seedId), new { floorNumber = 9, name = "x" }, NewUser("Manager"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>(Bulk(seedId, anyZone.Id), new { count = 1 }, NewUser())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await DeleteAsync<object>(Zone(seedId, anyZone.Id), null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PutAsync<object>(Slot(seedId, Guid.NewGuid()), new { slotType = "EV" }, NewUser("Staff"))).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeactivatedLot_StructureHiddenFromPublic_VisibleToAdmin()
    {
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);
        await CreateFloorOkAsync(admin, lot.Id, 0);
        await PostAsync<object>(DeactivateUrl(lot.Id), null, admin);

        (await GetAsync<List<FloorData>>(Floors(lot.Id))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<List<FloorData>>(Floors(lot.Id), admin)).Data!.Should().HaveCount(1);
    }

    // ── Floors ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Floors_Crud_DefaultsLikeSeed_UniqueNumber_TotalFloors()
    {
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);

        var ground = await CreateFloorOkAsync(admin, lot.Id, 0);
        ground.SlotPrefix.Should().Be("G");
        ground.ShortName.Should().Be("G");
        ground.Elevation.Should().Be(0f);

        var basement = await CreateFloorOkAsync(admin, lot.Id, -1);
        basement.SlotPrefix.Should().Be("B1");
        basement.Elevation.Should().BeApproximately(-3.8f, 0.001f);

        var first = await CreateFloorOkAsync(admin, lot.Id, 1);
        first.SlotPrefix.Should().Be("1");
        first.ShortName.Should().Be("F1");

        var dup = await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 1, name = "Trùng" }, admin);
        dup.Status.Should().Be(HttpStatusCode.Conflict);
        dup.Message.Should().Be("Bãi đỗ đã có tầng số này.");

        (await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 300, name = "Cao" }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 5, name = "" }, admin)).Errors.Should().ContainKey("name");
        (await PostAsync<FloorData>(Floors(lot.Id), new { floorNumber = 5, name = "T5", slotPrefix = "tầng" }, admin)).Errors.Should().ContainKey("slotPrefix");

        var put = await PutAsync<FloorData>(Floor(lot.Id, first.Id), new { floorNumber = 2, name = "Tầng hai", isRooftop = true }, admin);
        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.FloorNumber.Should().Be(2);
        put.Data.SlotPrefix.Should().Be("1", "the slot prefix never changes");
        put.Data.IsRooftop.Should().BeTrue();
        (await PutAsync<FloorData>(Floor(lot.Id, first.Id), new { floorNumber = 0, name = "x" }, admin)).Status.Should().Be(HttpStatusCode.Conflict);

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
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);
        var g = await CreateFloorOkAsync(admin, lot.Id, 0);
        var f1 = await CreateFloorOkAsync(admin, lot.Id, 1);

        var a = await CreateZoneOkAsync(admin, lot.Id, g.Id, "a");
        a.ZoneCode.Should().Be("A");

        var dup = await PostAsync<ZoneData>(Zones(lot.Id, f1.Id), new { zoneCode = "A", zoneName = "Khu A tầng 1" }, admin);
        dup.Status.Should().Be(HttpStatusCode.Conflict, "zone codes are unique in the whole lot");
        dup.Message.Should().Be("Mã khu đã tồn tại trong bãi đỗ.");

        (await PostAsync<ZoneData>(Zones(lot.Id, g.Id), new { zoneCode = "Á", zoneName = "x" }, admin)).Errors.Should().ContainKey("zoneCode");
        (await PostAsync<ZoneData>(Zones(lot.Id, g.Id), new { zoneCode = "TOOLONG", zoneName = "x" }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<ZoneData>(Zones(lot.Id, Guid.NewGuid()), new { zoneCode = "B", zoneName = "x" }, admin)).Status.Should().Be(HttpStatusCode.NotFound);

        var put = await PutAsync<ZoneData>(Zone(lot.Id, a.Id), new { zoneName = "Khu A mới", description = "Gần cửa" }, admin);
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
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);
        var g = await CreateFloorOkAsync(admin, lot.Id, 0);
        var a = await CreateZoneOkAsync(admin, lot.Id, g.Id, "A");

        var first = await BulkOkAsync(admin, lot.Id, a.Id, 12);
        first.Slots.Select(s => s.SlotCode).Should().Equal(Enumerable.Range(1, 12).Select(n => $"G-A{n:D2}"));
        first.Slots.Select(s => s.SlotNumber).Should().Equal(Enumerable.Range(1, 12));
        first.Slots.Should().OnlyContain(s => s.Status == "Available" && s.SlotType == "Standard");
        first.TotalCapacity.Should().Be(12);

        var ev = await BulkOkAsync(admin, lot.Id, a.Id, 3, slotType: "ev");
        ev.Slots.Select(s => s.SlotCode).Should().Equal("G-A13", "G-A14", "G-A15");
        ev.Slots.Should().OnlyContain(s => s.SlotType == "EV");
        ev.TotalCapacity.Should().Be(15);

        var taken = await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 3, startNumber = 14 }, admin);
        taken.Status.Should().Be(HttpStatusCode.Conflict);
        taken.Message.Should().Contain("G-A14").And.Contain("G-A15");

        var later = await BulkOkAsync(admin, lot.Id, a.Id, 2, startNumber: 100);
        later.Slots.Select(s => s.SlotCode).Should().Equal("G-A100", "G-A101");

        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 201 }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 0 }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 5, startNumber = 998 }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 1, slotType = "Motorbike" }, admin)).Errors.Should().ContainKey("slotType");
        (await PostAsync<BulkData>(Bulk(lot.Id, a.Id), new { count = 1, slotType = "3" }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);

        var detail = (await GetLotAsync(lot.Id)).Data!;
        detail.Slots.Total.Should().Be(17);
        detail.Slots.Available.Should().Be(17);
        (await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Id == lot.Id).Select(l => l.TotalCapacity).SingleAsync())).Should().Be(17);

        var zoneSlots = await GetAsync<List<SlotData>>(ZoneSlots(lot.Id, a.Id));
        zoneSlots.Data!.Should().HaveCount(17);
        zoneSlots.Body.Should().Contain("\"status\":\"Available\"", "the new API returns enums as strings");
    }

    [Fact]
    public async Task UpdateSlot_ChangesTypeElevatorAndOptionalPosition()
    {
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);
        var g = await CreateFloorOkAsync(admin, lot.Id, 0);
        var a = await CreateZoneOkAsync(admin, lot.Id, g.Id, "A");
        var slot = (await BulkOkAsync(admin, lot.Id, a.Id, 1)).Slots[0];

        var put = await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "SubscriptionOnly", isNearElevator = true, positionX = 12.5f, rotationY = 3.14f }, admin);
        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.SlotType.Should().Be("SubscriptionOnly");
        put.Data.IsNearElevator.Should().BeTrue();
        put.Data.PositionX.Should().Be(12.5f);
        put.Data.PositionZ.Should().Be(0f, "omitted coordinates keep their value");

        var again = await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "Handicap", isNearElevator = false }, admin);
        again.Data!.PositionX.Should().Be(12.5f);
        again.Data.SlotType.Should().Be("Handicap");

        (await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "", isNearElevator = false }, admin)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PutAsync<SlotData>(Slot(lot.Id, slot.Id), new { slotType = "EV", positionX = 1e9f }, admin)).Errors.Should().ContainKey("positionX");
        (await PutAsync<SlotData>(Slot(lot.Id, Guid.NewGuid()), new { slotType = "EV" }, admin)).Status.Should().Be(HttpStatusCode.NotFound);

        // The numeric value stays what the 3D viewer reads
        var stored = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slot.Id).Select(s => s.SlotType).SingleAsync());
        stored.Should().Be(SlotType.Handicap);
        ((byte)stored).Should().Be(2);
    }

    // ── Soft delete ─────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteSlot_IsSoft_BlockedWhenOccupiedOrReserved_KeepsHistory_CodeNotReused()
    {
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);
        var g = await CreateFloorOkAsync(admin, lot.Id, 0, slotPrefix: "X9");
        var z = await CreateZoneOkAsync(admin, lot.Id, g.Id, "Q" + Random.Shared.Next(1000, 9999));
        var slots = (await BulkOkAsync(admin, lot.Id, z.Id, 3)).Slots;
        var target = slots[2];

        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Occupied, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        var occupied = await DeleteAsync<object>(Slot(lot.Id, target.Id), admin);
        occupied.Status.Should().Be(HttpStatusCode.Conflict);
        occupied.Message.Should().Be("Không thể xóa ô đang có xe đỗ hoặc đã được đặt trước.");

        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Reserved, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync<object>(Slot(lot.Id, target.Id), admin)).Status.Should().Be(HttpStatusCode.Conflict);

        (await PatchSlotStatusAsync(target.SlotCode, (int)SlotStatus.Available, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync<object>(Slot(lot.Id, target.Id), admin)).Status.Should().Be(HttpStatusCode.OK);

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
        deletedBy.Should().Be(admin.UserId);
        history.Should().Be(3);

        // Numbering continues after the deleted code instead of reusing it
        var next = await BulkOkAsync(admin, lot.Id, z.Id, 1);
        next.Slots[0].SlotNumber.Should().Be(4);
        (await DeleteAsync<object>(Slot(lot.Id, target.Id), admin)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteZoneAndFloor_OnlyWithoutActiveSlots_ThenCodesCanBeReusedForNewZones()
    {
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);
        var g = await CreateFloorOkAsync(admin, lot.Id, 0);
        var a = await CreateZoneOkAsync(admin, lot.Id, g.Id, "A");
        var slots = (await BulkOkAsync(admin, lot.Id, a.Id, 2)).Slots;

        var zoneBlocked = await DeleteAsync<object>(Zone(lot.Id, a.Id), admin);
        zoneBlocked.Status.Should().Be(HttpStatusCode.Conflict);
        zoneBlocked.Message.Should().Be("Không thể xóa khu còn ô đỗ đang hoạt động. Hãy xóa các ô trong khu trước.");
        var floorBlocked = await DeleteAsync<object>(Floor(lot.Id, g.Id), admin);
        floorBlocked.Status.Should().Be(HttpStatusCode.Conflict);
        floorBlocked.Message.Should().Be("Không thể xóa tầng còn ô đỗ đang hoạt động. Hãy xóa các ô trong tầng trước.");

        foreach (var s in slots)
        {
            (await DeleteAsync<object>(Slot(lot.Id, s.Id), admin)).Status.Should().Be(HttpStatusCode.OK);
        }

        (await DeleteAsync<object>(Floor(lot.Id, g.Id), admin)).Status.Should().Be(HttpStatusCode.OK, "a floor without active slots can be deleted with its zones");
        (await GetAsync<ZoneData>(Zone(lot.Id, a.Id))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<List<FloorData>>(Floors(lot.Id))).Data!.Should().BeEmpty();
        (await GetLotAsync(lot.Id)).Data!.TotalFloors.Should().Be(0);

        // Number 0 and code A are free again; new slots skip the codes kept by deleted slots
        var g2 = await CreateFloorOkAsync(admin, lot.Id, 0);
        var a2 = await CreateZoneOkAsync(admin, lot.Id, g2.Id, "A");
        (await BulkOkAsync(admin, lot.Id, a2.Id, 1)).Slots[0].SlotCode.Should().Be("G-A03");

        var b = await CreateZoneOkAsync(admin, lot.Id, g2.Id, "B");
        (await DeleteAsync<object>(Zone(lot.Id, b.Id), admin)).Status.Should().Be(HttpStatusCode.OK);
        (await GetAsync<List<ZoneData>>(Zones(lot.Id, g2.Id))).Data!.Select(z => z.ZoneCode).Should().Equal("A");
    }

    // ── Old slots API with several lots ─────────────────────────────────

    [Fact]
    public async Task OldSlotsApi_DefaultsToSeedLot_LotIdSelectsLot_AmbiguousCodeNeedsLotId()
    {
        var admin = NewAdmin();
        var seedId = await SeedLotIdAsync();
        var lot = await CreateOkAsync(admin);
        var g = await CreateFloorOkAsync(admin, lot.Id, 0);
        var zoneCode = "Z" + Random.Shared.Next(100, 999);
        var z = await CreateZoneOkAsync(admin, lot.Id, g.Id, zoneCode);
        await BulkOkAsync(admin, lot.Id, z.Id, 4);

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
            data[0].GetProperty("status").ValueKind.Should().Be(JsonValueKind.Number);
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
        var shared = await CreateZoneOkAsync(admin, lot.Id, g.Id, "A");
        var copy = (await BulkOkAsync(admin, lot.Id, shared.Id, 1)).Slots.Single();
        copy.SlotCode.Should().Be("G-A01", "the seed lot also has G-A01");
        try
        {
            var ambiguous = await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Maintenance);
            ambiguous.Status.Should().Be(HttpStatusCode.Conflict);
            ambiguous.Message.Should().Be("Mã ô G-A01 có ở nhiều bãi đỗ. Vui lòng truyền lotId.");

            (await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Maintenance, lot.Id)).Status.Should().Be(HttpStatusCode.OK);
            (await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == copy.Id).Select(s => s.Status).SingleAsync()))
                .Should().Be(SlotStatus.Maintenance);

            var seedStatus = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.ParkingLotId == seedId && s.SlotCode == "G-A01").Select(s => s.Status).SingleAsync());
            seedStatus.Should().NotBe(SlotStatus.Maintenance, "only the slot of the given lot changed");
        }
        finally
        {
            // Leave the copy deleted (soft) and Available
            await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Available, lot.Id);
            (await DeleteAsync<object>(Slot(lot.Id, copy.Id), admin)).Status.Should().Be(HttpStatusCode.OK);
        }

        (await PatchSlotStatusAsync("G-A01", (int)SlotStatus.Available, seedId)).Status.Should().Be(HttpStatusCode.OK, "with lotId the seed slot is always reachable");
    }
}
