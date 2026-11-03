using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.Shared;

namespace SmartParking.Parking.Tests.ParkingLots;

/// <summary>
/// Integration tests for the parking lots (TASK_PARKING_LOT_CRUD, đợt 1, kịch bản 1–12): public reads, admin creates /
/// deactivates, the lot's manager edits it (TASK_MANAGER_ROLE).
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingLotApiTests : ParkingApiTestBase
{
    public ParkingLotApiTests(ParkingApiFactory factory) : base(factory) { }

    private Task<Guid> SeedLotIdAsync() =>
        Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Code == ParkingDataSeeder.SeedLotCode).Select(l => l.Id).SingleAsync());

    // ── 1. Anonymous: read OK, write 401 ────────────────────────────────

    [Fact]
    public async Task S01_Anonymous_CanRead_ButCannotWrite()
    {
        var seedId = await SeedLotIdAsync();

        (await ListAsync()).Status.Should().Be(HttpStatusCode.OK);
        (await GetLotAsync(seedId)).Status.Should().Be(HttpStatusCode.OK);

        (await CreateAsync(LotBody($"Bãi {Tag()}"), null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PutAsync<object>(ManagerItemUrl(seedId), LotBody($"Bãi {Tag()}"), null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PatchAsync<object>(StatusUrl(seedId), new { status = "Closed" }, null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PostAsync<object>(DeactivateUrl(seedId), null, null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PostAsync<object>(ActivateUrl(seedId), null, null)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ── 2. Non-admin roles: 403 ─────────────────────────────────────────

    [Theory]
    [InlineData("User")]
    [InlineData("Manager")]
    [InlineData("Staff")]
    public async Task S02_NonAdmin_GetsForbidden(string role)
    {
        var user = NewUser(role);

        var result = await CreateAsync(LotBody($"Bãi {Tag()}"), user);

        result.Status.Should().Be(HttpStatusCode.Forbidden);
        result.Success.Should().BeFalse();
        result.Message.Should().Be("Bạn không có quyền thực hiện thao tác này.");
    }

    // ── 3. Admin creates a lot ──────────────────────────────────────────

    [Fact]
    public async Task S03_Admin_CreatesLot_201_WithLocation_AndCreatedBy()
    {
        var admin = NewAdmin();
        var tag = Tag();

        var result = await CreateAsync(LotBody($"  Bãi   thử  {tag} ", code: $"Lot-{tag}"), admin);

        result.Status.Should().Be(HttpStatusCode.Created, result.Body);
        result.Raw.Headers.Location!.ToString().Should().EndWith($"/api/v1/parking-lots/{result.Data!.Id}");

        var lot = result.Data;
        lot.Code.Should().Be($"lot-{tag}");
        lot.Name.Should().Be($"Bãi thử {tag}");
        lot.Status.Should().Be("Open");
        lot.IsActive.Should().BeTrue();
        lot.Is24Hours.Should().BeFalse();
        lot.OpenTime.Should().Be("06:00");
        lot.CloseTime.Should().Be("22:30");
        lot.ContactPhone.Should().Be("0901234567");
        lot.Latitude.Should().Be(10.772123m);
        lot.Amenities.Should().BeEquivalentTo("EvCharging", "Camera");
        lot.SupportedVehicleTypes.Should().Equal("Car");
        lot.SearchRadiusMeters.Should().Be(1500);
        // Audit ids are stored but never serialized
        (await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Id == lot.Id).Select(l => new { l.CreatedBy, l.UpdatedBy, l.ManagerId }).SingleAsync())).CreatedBy.Should().Be(admin.UserId);
        result.Body.Should().NotContain("createdBy").And.NotContain("updatedBy");
        lot.UpdatedAt.Should().BeNull();
        lot.Slots.Total.Should().Be(0);
        result.Body.Should().Contain("\"createdAt\":\"").And.MatchRegex("\"createdAt\":\"[^\"]+Z\"");

        var fetched = await GetLotAsync(lot.Id);
        fetched.Status.Should().Be(HttpStatusCode.OK);
        fetched.Data!.Name.Should().Be(lot.Name);
        fetched.Body.Should().NotContain("createdBy", "audit ids are never serialized");

        (await ListAsync($"?search={tag}")).Data!.Items.Should().ContainSingle(x => x.Id == lot.Id);
    }

    [Fact]
    public async Task S03b_CodeIsGeneratedFromName_WhenMissing_WithSuffixWhenTaken()
    {
        var admin = NewAdmin();
        var tag = Tag();

        var first = await CreateOkAsync(admin, $"Bãi Đỗ Xe Đà Nẵng {tag}", "1 Bạch Đằng, Hải Châu");
        var second = await CreateOkAsync(admin, $"Bãi Đỗ Xe Đà Nẵng {tag}", "2 Bạch Đằng, Hải Châu");
        var third = await CreateOkAsync(admin, $"Bãi Đỗ Xe Đà Nẵng {tag}", "3 Bạch Đằng, Hải Châu");

        first.Code.Should().Be($"bai-do-xe-da-nang-{tag}");
        second.Code.Should().Be($"bai-do-xe-da-nang-{tag}-2");
        third.Code.Should().Be($"bai-do-xe-da-nang-{tag}-3");
    }

    [Fact]
    public async Task S03c_OnlyCarsAreSupported()
    {
        // The system supports cars only (OR-LOT-10): motorbikes are rejected
        var admin = NewAdmin();
        var body = With(LotBody($"Bãi hỗn hợp {Tag()}"), "supportedVehicleTypes", new[] { "Car", "Motorbike" });

        var result = await CreateAsync(body, admin);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors!.Values.SelectMany(v => v).Should().Contain("Loại phương tiện không hợp lệ. Hệ thống chỉ hỗ trợ ô tô (Car).");

        var car = await CreateAsync(With(LotBody($"Bãi ô tô {Tag()}"), "supportedVehicleTypes", new[] { "car" }), admin);
        car.Status.Should().Be(HttpStatusCode.Created, car.Body);
        car.Data!.SupportedVehicleTypes.Should().Equal("Car");
    }

    // ── 4. Validation ───────────────────────────────────────────────────

    public static TheoryData<string, object?, string> InvalidFields => new()
    {
        { "latitude", 91m, "latitude" },
        { "latitude", null, "latitude" },
        { "longitude", -181m, "longitude" },
        { "name", "", "name" },
        { "name", new string('a', 151), "name" },
        { "address", "  ", "address" },
        { "contactPhone", "12345", "contactPhone" },
        { "contactPhone", "0123456789", "contactPhone" },
        { "heightLimitMeters", 1.2m, "heightLimitMeters" },
        { "heightLimitMeters", 5.5m, "heightLimitMeters" },
        { "openTime", "25:00", "openTime" },
        { "closeTime", "06:00", "closeTime" },
        { "amenities", new[] { "Pool" }, "amenities" },
        { "supportedVehicleTypes", new[] { "Truck" }, "supportedVehicleTypes" },
        { "searchRadiusMeters", 50, "searchRadiusMeters" },
        { "entranceLongitude", null, "entranceLatitude" },
        { "code", "Có Dấu!", "code" },
        { "description", new string('x', 1001), "description" }
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task S04_InvalidData_Returns400_WithFieldError(string field, object? value, string errorField)
    {
        var admin = NewAdmin();

        var result = await CreateAsync(With(LotBody($"Bãi {Tag()}"), field, value), admin);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Message.Should().Be("Dữ liệu không hợp lệ. Vui lòng kiểm tra lại.");
        result.Errors.Should().ContainKey(errorField);
        result.Errors![errorField].Should().OnlyContain(m => !string.IsNullOrWhiteSpace(m));
    }

    [Fact]
    public async Task S04b_MalformedJson_Returns400_InStandardFormat()
    {
        var admin = NewAdmin();

        var result = await CreateAsync(With(LotBody($"Bãi {Tag()}"), "latitude", "không phải số"), admin);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.Success.Should().BeFalse();
        result.Errors.Should().NotBeNull();
    }

    [Fact]
    public async Task S04c_24HoursLot_DoesNotNeedOpeningHours()
    {
        var admin = NewAdmin();
        var body = With(With(With(LotBody($"Bãi {Tag()}"), "is24Hours", true), "openTime", null), "closeTime", null);

        var result = await CreateAsync(body, admin);

        result.Status.Should().Be(HttpStatusCode.Created, result.Body);
        result.Data!.Is24Hours.Should().BeTrue();
        result.Data.OpenTime.Should().BeNull();
    }

    // ── 5. Duplicates ───────────────────────────────────────────────────

    [Fact]
    public async Task S05_DuplicateCode_Returns400()
    {
        var admin = NewAdmin();
        var lot = await CreateOkAsync(admin);

        var result = await CreateAsync(LotBody($"Bãi khác {Tag()}", code: lot.Code.ToUpperInvariant()), admin);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.Message.Should().Be("Mã bãi đỗ đã tồn tại.");
    }

    [Fact]
    public async Task S05b_DuplicateNameAndAddress_OfActiveLot_Returns400_IgnoringCaseAndSpaces()
    {
        var admin = NewAdmin();
        var name = $"Bãi Trùng {Tag()}";
        var lot = await CreateOkAsync(admin, name, "10 Pasteur, Quận 3");

        var result = await CreateAsync(LotBody($"  {name.ToUpperInvariant()} ", "10   pasteur, quận 3"), admin);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.Message.Should().Be("Đã có bãi đỗ cùng tên tại địa chỉ này.");

        // A deactivated lot frees its name + address
        (await PostAsync<ParkingLotData>(DeactivateUrl(lot.Id), null, admin)).Status.Should().Be(HttpStatusCode.OK);
        (await CreateAsync(LotBody(name, "10 Pasteur, Quận 3"), admin)).Status.Should().Be(HttpStatusCode.Created);

        // ... and the old one cannot be activated again while the new one uses them
        var activate = await PostAsync<ParkingLotData>(ActivateUrl(lot.Id), null, admin);
        activate.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── 6. Update ───────────────────────────────────────────────────────

    [Fact]
    public async Task S06_Put_UpdatesFields_AndAudit_KeepsCodeAndCreatedBy()
    {
        // The admin creates the lot for its manager; the manager edits it
        var creator = NewAdmin();
        var editor = NewManager();
        var lot = (await CreateAsync(With(LotBody($"Bãi thử {Tag()}"), "managerId", editor.UserId), creator)).Data!;
        var newName = $"Bãi đổi tên {Tag()}";

        var body = With(With(LotBody(newName, "99 Hai Bà Trưng, Quận 1"), "code", "ma-moi-khong-duoc-doi"), "amenities", Array.Empty<string>());
        var result = await PutAsync<ParkingLotData>(ManagerItemUrl(lot.Id), body, editor);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var updated = result.Data!;
        updated.Name.Should().Be(newName);
        updated.Address.Should().Be("99 Hai Bà Trưng, Quận 1");
        updated.Amenities.Should().BeEmpty();
        updated.Code.Should().Be(lot.Code);
        var stored = (await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Id == lot.Id).Select(l => new { l.CreatedBy, l.UpdatedBy, l.ManagerId }).SingleAsync()));
        (stored.CreatedBy, stored.UpdatedBy, stored.ManagerId).Should().Be((creator.UserId, editor.UserId, editor.UserId));
        updated.UpdatedAt.Should().NotBeNull();
        updated.UpdatedAt!.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        ResponseShapeTests.AssertFields(JsonDocument.Parse(result.Body).RootElement.GetProperty("data"),
            ["createdBy", "updatedBy", "managerId", "hourlyPrice", "distanceMeters", "distanceText"], ["createdAt", "updatedAt"]);
    }

    [Fact]
    public async Task S06b_Put_UnknownLot_Returns404()
    {
        var result = await PutAsync<ParkingLotData>(ManagerItemUrl(Guid.NewGuid()), LotBody($"Bãi {Tag()}"), NewManager());

        result.Status.Should().Be(HttpStatusCode.NotFound);
        result.Message.Should().Be("Không tìm thấy bãi đỗ.");
    }

    // ── 7. Status ───────────────────────────────────────────────────────

    [Fact]
    public async Task S07_ChangeStatus_Closed_StillListed_SameStatusAgain400_HookCalled()
    {
        var manager = NewManager();
        var tag = Tag();
        var lot = await CreateOkAsync(manager, $"Bãi trạng thái {tag}");

        var result = await PatchAsync<ParkingLotData>(StatusUrl(lot.Id), new { status = "closed", reason = "Sửa đường ống" }, manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Status.Should().Be("Closed");
        result.Data.StatusReason.Should().Be("Sửa đường ống");
        (await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Id == lot.Id).Select(l => new { l.CreatedBy, l.UpdatedBy, l.ManagerId }).SingleAsync())).UpdatedBy.Should().Be(manager.UserId);
        result.Body.Should().NotContain("updatedBy").And.NotContain("managerId");

        var list = await ListAsync($"?search={tag}");
        list.Data!.Items.Should().ContainSingle(x => x.Id == lot.Id && x.Status == "Closed");

        var again = await PatchAsync<ParkingLotData>(StatusUrl(lot.Id), new { status = "Closed" }, manager);
        again.Status.Should().Be(HttpStatusCode.BadRequest);
        again.Message.Should().Be("Bãi đỗ đã ở trạng thái này.");

        Factory.Notifier.Changes.Should().Contain(c =>
            c.LotId == lot.Id && c.OldStatus == ParkingLotStatus.Open && c.NewStatus == ParkingLotStatus.Closed && c.ChangedBy == manager.UserId);

        (await PatchAsync<ParkingLotData>(StatusUrl(lot.Id), new { status = "Maintenance" }, manager)).Data!.Status.Should().Be("Maintenance");
        (await PatchAsync<ParkingLotData>(StatusUrl(lot.Id), new { status = "Sleeping" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await PatchAsync<ParkingLotData>(StatusUrl(lot.Id), new { status = "1" }, manager)).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── 8. Deactivate / activate ────────────────────────────────────────

    [Fact]
    public async Task S08_Deactivate_HidesFromPublic_AdminStillSees_ActivateRestores()
    {
        var admin = NewAdmin();
        var user = NewUser();
        var tag = Tag();
        var lot = await CreateOkAsync(admin, $"Bãi ngừng {tag}");

        var deactivated = await PostAsync<ParkingLotData>(DeactivateUrl(lot.Id), null, admin);
        deactivated.Status.Should().Be(HttpStatusCode.OK);
        deactivated.Data!.IsActive.Should().BeFalse();

        (await ListAsync($"?search={tag}")).Data!.Items.Should().BeEmpty();
        (await ListAsync($"?search={tag}&includeInactive=true", user)).Data!.Items.Should().BeEmpty("only admins can include inactive lots");
        (await GetLotAsync(lot.Id)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetLotAsync(lot.Id, user)).Status.Should().Be(HttpStatusCode.NotFound);

        (await ListAsync($"?search={tag}&includeInactive=true", admin)).Data!.Items.Should().ContainSingle(x => x.Id == lot.Id && !x.IsActive);
        (await GetLotAsync(lot.Id, admin)).Status.Should().Be(HttpStatusCode.OK);

        var again = await PostAsync<ParkingLotData>(DeactivateUrl(lot.Id), null, admin);
        again.Status.Should().Be(HttpStatusCode.BadRequest);
        again.Message.Should().Be("Bãi đỗ đã ngừng hoạt động.");

        (await PostAsync<ParkingLotData>(ActivateUrl(lot.Id), null, admin)).Data!.IsActive.Should().BeTrue();
        (await ListAsync($"?search={tag}")).Data!.Items.Should().ContainSingle(x => x.Id == lot.Id);
        (await GetLotAsync(lot.Id)).Status.Should().Be(HttpStatusCode.OK);
        (await PostAsync<ParkingLotData>(ActivateUrl(lot.Id), null, admin)).Message.Should().Be("Bãi đỗ đang hoạt động.");

        Factory.Notifier.Changes.Should().Contain(c => c.LotId == lot.Id && c.WasActive && !c.IsActive);
    }

    // ── 9. Slot statistics ──────────────────────────────────────────────

    [Fact]
    public async Task S09_SeedLotStatistics_MatchTheSlots()
    {
        var seedId = await SeedLotIdAsync();

        async Task AssertMatchesDbAsync()
        {
            var expected = await Factory.WithDbAsync(async db =>
            {
                var slots = db.ParkingSlots.Where(s => s.ParkingLotId == seedId);
                return new
                {
                    Total = await slots.CountAsync(),
                    Available = await slots.CountAsync(s => s.Status == SlotStatus.Available),
                    Reserved = await slots.CountAsync(s => s.Status == SlotStatus.Reserved),
                    Occupied = await slots.CountAsync(s => s.Status == SlotStatus.Occupied),
                    Maintenance = await slots.CountAsync(s => s.Status == SlotStatus.Maintenance)
                };
            });

            var stats = (await GetLotAsync(seedId)).Data!.Slots;
            stats.Total.Should().Be(expected.Total).And.Be(ParkingDataSeeder.SeedSlotCount);
            stats.Available.Should().Be(expected.Available);
            stats.Reserved.Should().Be(expected.Reserved);
            stats.Occupied.Should().Be(expected.Occupied);
            stats.Maintenance.Should().Be(expected.Maintenance);
            stats.OccupancyRate.Should().Be(Math.Round((expected.Occupied + expected.Reserved) * 100.0 / expected.Total, 1));
        }

        await AssertMatchesDbAsync();

        // Change one available slot through the existing slots API: the statistics follow
        var slotCode = await Factory.WithDbAsync(db => db.ParkingSlots
            .Where(s => s.ParkingLotId == seedId && s.Status == SlotStatus.Available)
            .OrderBy(s => s.SlotCode).Select(s => s.SlotCode).FirstAsync());
        var before = (await GetLotAsync(seedId)).Data!.Slots;

        (await PatchAsync<object>($"/api/v1/slots/{slotCode}/status?lotId={seedId}", new { status = 2, plateNumber = "51K12345" }, NewAdmin()))
            .Status.Should().Be(HttpStatusCode.OK);

        var after = (await GetLotAsync(seedId)).Data!.Slots;
        after.Occupied.Should().Be(before.Occupied + 1);
        after.Available.Should().Be(before.Available - 1);
        await AssertMatchesDbAsync();
    }

    // ── 10. Search, filter, paging ──────────────────────────────────────

    [Fact]
    public async Task S10_Search_IgnoresAccents_FiltersByStatus_Pages()
    {
        var manager = NewManager();
        var tag = Tag();
        var a = await CreateOkAsync(manager, $"Bãi Đà Nẵng Center {tag}", "12 Bạch Đằng, Hải Châu, Đà Nẵng");
        var b = await CreateOkAsync(manager, $"Bãi Nguyễn Huệ Mới {tag}", "70 Nguyễn Huệ, Quận 1");
        var c = await CreateOkAsync(manager, $"Bãi Đống Đa {tag}", "5 Tây Sơn, Đống Đa, Hà Nội");
        await PatchAsync<ParkingLotData>(StatusUrl(c.Id), new { status = "Maintenance" }, manager);

        (await ListAsync($"?search=da nang center {tag}")).Data!.Items.Select(x => x.Id).Should().Equal(a.Id);
        (await ListAsync($"?search=DONG DA {tag}")).Data!.Items.Select(x => x.Id).Should().Equal(c.Id);
        (await ListAsync($"?search=nguyen hue moi {tag}")).Data!.Items.Select(x => x.Id).Should().Equal(b.Id);
        (await ListAsync("?search=bach dang, hai chau")).Data!.Items.Should().Contain(x => x.Id == a.Id, "address is searched too");
        (await ListAsync("?search=to hien thanh")).Data!.Items.Should().Contain(x => x.Code == ParkingDataSeeder.SeedLotCode, "the seeded 'Bãi xe nhiều tầng A'");

        var maintenance = await ListAsync($"?search={tag}&status=maintenance");
        maintenance.Data!.Items.Select(x => x.Id).Should().Equal(c.Id);

        var page1 = await ListAsync($"?search={tag}&page=1&pageSize=2");
        page1.Data!.TotalCount.Should().Be(3);
        page1.Data.TotalPages.Should().Be(2);
        page1.Data.Items.Should().HaveCount(2);
        var page2 = await ListAsync($"?search={tag}&page=2&pageSize=2");
        page2.Data!.Items.Should().HaveCount(1);
        page1.Data.Items.Concat(page2.Data.Items).Select(x => x.Id).Should().BeEquivalentTo(new[] { a.Id, b.Id, c.Id });

        (await ListAsync("?pageSize=51")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await ListAsync("?page=0")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await ListAsync("?status=Unknown")).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── 11. Existing slots endpoints unchanged ──────────────────────────

    [Fact]
    public async Task S11_ExistingSlotEndpoints_StillWork_AndFacilityInfoUsesSeedLot()
    {
        await CreateOkAsync(NewAdmin()); // a newer lot must not change facility-info

        var facility = await Client.GetAsync("/api/v1/slots/facility-info");
        facility.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = JsonDocument.Parse(await facility.Content.ReadAsStringAsync()))
        {
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("code").GetString().Should().Be(ParkingDataSeeder.SeedLotCode);
            data.GetProperty("totalCapacity").GetInt32().Should().Be(ParkingDataSeeder.SeedSlotCount);
            data.GetProperty("floors").GetArrayLength().Should().Be(4);
        }

        var all = await Client.GetAsync("/api/v1/slots");
        all.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = JsonDocument.Parse(await all.Content.ReadAsStringAsync()))
        {
            var slots = doc.RootElement.GetProperty("data");
            slots.GetArrayLength().Should().Be(ParkingDataSeeder.SeedSlotCount);
            slots[0].GetProperty("status").ValueKind.Should().Be(JsonValueKind.String, "status is string enum");
        }

        (await Client.GetAsync("/api/v1/slots/floor-number/0")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync("/api/v1/slots?floor=1")).StatusCode.Should().Be(HttpStatusCode.OK);

        var floorId = await Factory.WithDbAsync(db => db.ParkingFloors.Where(f => f.FloorNumber == 2).Select(f => f.Id).FirstAsync());
        (await Client.GetAsync($"/api/v1/slots/floor/{floorId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ── 12. Sessions ────────────────────────────────────────────────────

    [Fact]
    public async Task S12_TokenOfReplacedSession_Returns401SessionTerminated()
    {
        var admin = NewAdmin();
        var oldToken = admin.Token;
        LoginAgain(admin);

        var result = await SendWithTokenAsync<ParkingLotData>(HttpMethod.Post, AdminBase, LotBody($"Bãi {Tag()}"), oldToken);

        result.Status.Should().Be(HttpStatusCode.Unauthorized);
        result.ErrorCode.Should().Be("SESSION_TERMINATED");

        (await CreateAsync(LotBody($"Bãi {Tag()}"), admin)).Status.Should().Be(HttpStatusCode.Created);

        // Public endpoints keep working with a stale token (treated as anonymous)
        (await SendWithTokenAsync<object>(HttpMethod.Get, Base, null, oldToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task S12b_RedisUnavailable_Returns500()
    {
        var admin = NewAdmin();
        Factory.Sessions.Unavailable = true;
        try
        {
            var result = await CreateAsync(LotBody($"Bãi {Tag()}"), admin);

            result.Status.Should().Be(HttpStatusCode.InternalServerError);
            result.ErrorCode.Should().Be("SESSION_VALIDATION_UNAVAILABLE");
        }
        finally
        {
            Factory.Sessions.Unavailable = false;
        }
    }

    // ── 13. Filter & Sort (US-3.2) ──────────────────────────────────────

    [Fact]
    public async Task S13a_FilterByDistance_ReturnsLotsWithinRadius_AndCalculatesDistance()
    {
        var admin = NewAdmin();
        var tag = Tag();

        // Lot A near user location (District 1, HCM: 10.772123, 106.698765)
        var bodyA = With(LotBody($"Bãi Gần {tag}"), "latitude", 10.772123m);
        bodyA = With(bodyA, "longitude", 106.698765m);
        var lotA = (await CreateAsync(bodyA, admin)).Data!;

        // Lot B far from user location (Thu Duc: ~11km away: 10.850000, 106.770000)
        var bodyB = With(LotBody($"Bãi Xa {tag}"), "latitude", 10.850000m);
        bodyB = With(bodyB, "longitude", 106.770000m);
        var lotB = (await CreateAsync(bodyB, admin)).Data!;

        // Query with user location at Lot A and radius 3000m
        var result = await ListAsync($"?search={tag}&userLat=10.772123&userLng=106.698765&radiusMeters=3000");

        result.Status.Should().Be(HttpStatusCode.OK);
        result.Data!.Items.Should().ContainSingle(x => x.Id == lotA.Id);
        result.Data.Items.Should().NotContain(x => x.Id == lotB.Id);

        var item = result.Data.Items.Single(x => x.Id == lotA.Id);
        item.DistanceMeters.Should().BeLessThan(50);
        item.DistanceText.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task S13b_FilterByPrice_ReturnsLotsWithinRange()
    {
        var manager = NewManager();
        var tag = Tag();

        // Lot A has default tariff with HourlyPrice = 10,000
        var lotA = await CreateOkAsync(manager, $"Bãi Giá Thấp {tag}");

        // Lot B has custom tariff with HourlyPrice = 30,000
        var lotB = await CreateOkAsync(manager, $"Bãi Giá Cao {tag}");
        var tariffB = new Dictionary<string, object?>
        {
            ["graceMinutes"] = 10,
            ["roundingMinutes"] = 15,
            ["firstBlockMinutes"] = 60,
            ["firstBlockPrice"] = 40_000L,
            ["hourlyPrice"] = 30_000L,
            ["extendedBlockMinutes"] = 720,
            ["extendedBlockPrice"] = 120_000L,
            ["overnightFee"] = 60_000L,
            ["overnightStart"] = "23:00",
            ["overnightEnd"] = "05:30",
            ["monthlyFee"] = 2_000_000L,
            ["maxDynamicMultiplier"] = 1.2m
        };
        (await PutAsync<object>($"{ManagerBase}/{lotB.Id}/pricing", tariffB, manager)).Status.Should().Be(HttpStatusCode.OK);

        // Filter minPrice=20,000 -> only lotB
        var resHigh = await ListAsync($"?search={tag}&minPrice=20000");
        resHigh.Status.Should().Be(HttpStatusCode.OK);
        resHigh.Data!.Items.Should().ContainSingle(x => x.Id == lotB.Id);
        resHigh.Data.Items.Should().NotContain(x => x.Id == lotA.Id);

        // Filter maxPrice=15,000 -> only lotA
        var resLow = await ListAsync($"?search={tag}&maxPrice=15000");
        resLow.Status.Should().Be(HttpStatusCode.OK);
        resLow.Data!.Items.Should().ContainSingle(x => x.Id == lotA.Id);
        resLow.Data.Items.Should().NotContain(x => x.Id == lotB.Id);
    }

    [Fact]
    public async Task S13c_FilterByEvCharging_ReturnsOnlyLotsWithEv()
    {
        var admin = NewAdmin();
        var tag = Tag();

        // Lot A has EV charging
        var bodyA = With(LotBody($"Bãi Có EV {tag}"), "amenities", new[] { "EvCharging" });
        var lotA = (await CreateAsync(bodyA, admin)).Data!;

        // Lot B has NO EV charging
        var bodyB = With(LotBody($"Bãi Không EV {tag}"), "amenities", new string[] { });
        var lotB = (await CreateAsync(bodyB, admin)).Data!;

        var result = await ListAsync($"?search={tag}&hasEvCharging=true");

        result.Status.Should().Be(HttpStatusCode.OK);
        result.Data!.Items.Should().ContainSingle(x => x.Id == lotA.Id);
        result.Data.Items.Should().NotContain(x => x.Id == lotB.Id);
        result.Data.Items.Single(x => x.Id == lotA.Id).HasEvCharging.Should().BeTrue();
    }

    [Fact]
    public async Task S13d_SortByDistance_OrdersCorrectly()
    {
        var admin = NewAdmin();
        var tag = Tag();

        // User at 10.770000, 106.690000
        // Near lot: 10.771000, 106.691000 (~150m)
        var nearBody = With(With(LotBody($"Bãi Gần Nhất {tag}"), "latitude", 10.771000m), "longitude", 106.691000m);
        var nearLot = (await CreateAsync(nearBody, admin)).Data!;

        // Far lot: 10.785000, 106.705000 (~2.3km)
        var farBody = With(With(LotBody($"Bãi Xa Hơn {tag}"), "latitude", 10.785000m), "longitude", 106.705000m);
        var farLot = (await CreateAsync(farBody, admin)).Data!;

        // Ascending distance: nearLot must come before farLot
        var ascRes = await ListAsync($"?search={tag}&userLat=10.770000&userLng=106.690000&sortBy=distance&sortOrder=asc");
        ascRes.Status.Should().Be(HttpStatusCode.OK);
        var ascIds = ascRes.Data!.Items.Select(x => x.Id).ToList();
        ascIds.IndexOf(nearLot.Id).Should().BeLessThan(ascIds.IndexOf(farLot.Id));

        // Descending distance: farLot must come before nearLot
        var descRes = await ListAsync($"?search={tag}&userLat=10.770000&userLng=106.690000&sortBy=distance&sortOrder=desc");
        descRes.Status.Should().Be(HttpStatusCode.OK);
        var descIds = descRes.Data!.Items.Select(x => x.Id).ToList();
        descIds.IndexOf(farLot.Id).Should().BeLessThan(descIds.IndexOf(nearLot.Id));
    }

    [Theory]
    [InlineData("?minPrice=-10")]
    [InlineData("?maxPrice=-20")]
    [InlineData("?minPrice=50000&maxPrice=30000")]
    [InlineData("?radiusMeters=1000")]
    [InlineData("?sortBy=distance")]
    [InlineData("?sortBy=invalid_sort")]
    [InlineData("?sortOrder=invalid_order")]
    public async Task S13e_InvalidFilterOrSortParameters_Return400BadRequest(string invalidQuery)
    {
        var result = await ListAsync(invalidQuery);
        result.Status.Should().Be(HttpStatusCode.BadRequest);
    }
}

