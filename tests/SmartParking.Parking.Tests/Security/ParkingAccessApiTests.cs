using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.ParkingLots;
using SmartParking.Parking.Tests.ParkingStructure;
using SmartParking.Parking.Tests.Reservations;

namespace SmartParking.Parking.Tests.Security;

/// <summary>
/// Regression tests for the Sprint 4 API security fixes in Parking (handoff 11/11): who may act on which lot,
/// which routes are gone, and which fields anonymous callers no longer see.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingAccessApiTests : ParkingApiTestBase
{
    private const string Plate = "51K-777.66";
    private const string AssignmentsBase = "/api/v1/staff-assignments";
    private const string ReservationsBase = "/api/v1/reservations";

    public ParkingAccessApiTests(ParkingApiFactory factory) : base(factory) { }

    private sealed record StaffAssignmentData(Guid Id, Guid StaffUserId, Guid ParkingLotId, bool IsActive);

    private sealed record MyLotsData(List<MyLotItem> AssignedLots);

    private sealed record MyLotItem(Guid LotId);

    // ── Arrange helpers ────────────────────────────────────────────────

    /// <summary>A lot of <paramref name="manager"/> with one floor, one zone and <paramref name="slots"/> slots.</summary>
    private async Task<(ParkingLotData Lot, List<SlotData> Slots)> LotWithSlotsAsync(TestUser manager, int slots = 1)
    {
        var lot = await CreateOkAsync(manager);
        var floor = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, manager)).Data!;
        var zone = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{floor.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, manager)).Data!;
        var bulk = (await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zone.Id}/slots/bulk", new { count = slots }, manager)).Data!;
        return (lot, bulk.Slots);
    }

    /// <summary>A Staff account known to the fake Identity directory.</summary>
    private TestUser NewStaff()
    {
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        return staff;
    }

    /// <summary>Puts the staff member on duty at the lot through the lot owner's route.</summary>
    private async Task OnDutyAsync(Guid lotId, TestUser staff, TestUser owner)
    {
        var result = await PostAsync<object>($"{ManagerBase}/{lotId}/staff", new { staffUserId = staff.UserId }, owner);
        result.Status.Should().Be(HttpStatusCode.Created, result.Body);
    }

    private Task<ApiResult<object>> SetStatusAsync(Guid lotId, string slotCode, int status, TestUser? user, object? extra = null)
    {
        var body = new Dictionary<string, object?> { ["status"] = status, ["plateNumber"] = Plate };
        if (extra != null)
        {
            foreach (var p in JsonSerializer.SerializeToElement(extra).EnumerateObject())
            {
                body[p.Name] = p.Value;
            }
        }

        return PatchAsync<object>($"/api/v1/slots/{slotCode}/status?lotId={lotId}", body, user);
    }

    private Task<ApiResult<ReservationData>> ReserveAsync(TestUser user, Guid lotId, Guid slotId, DateTime startUtc, DateTime endUtc) =>
        PostAsync<ReservationData>($"{ReservationsBase}/pending",
            new { parkingLotId = lotId, slotId, plateNumber = "51A-123.45", vehicleType = "car4", startTime = startUtc, endTime = endUtc }, user);

    private static DateTime TomorrowAt(int hourUtc) => DateTime.UtcNow.Date.AddDays(1).AddHours(hourUtc);

    // ── C3 + N12, H12: removed routes ──────────────────────────────────

    [Fact]
    public async Task ConfirmWithoutPayment_RouteIsGone_AndTheReservationStaysPending()
    {
        var (lot, slots) = await LotWithSlotsAsync(NewManager());
        var user = NewUser();
        var reservation = (await ReserveAsync(user, lot.Id, slots[0].Id, TomorrowAt(2), TomorrowAt(4))).Data!;

        var confirm = await PostAsync<object>($"{ReservationsBase}/{reservation.Id}/confirm", new { }, user);

        confirm.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        var status = await Factory.WithDbAsync(db => db.Reservations.Where(r => r.Id == reservation.Id).Select(r => r.Status).SingleAsync());
        status.Should().Be(ReservationStatus.Pending);
        var slotStatus = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slots[0].Id).Select(s => s.Status).SingleAsync());
        slotStatus.Should().Be(SlotStatus.Available, "a booking for tomorrow must not lock the slot now");
    }

    [Fact]
    public async Task HoldSlot_RouteIsGone_AndTheSlotStaysAvailable()
    {
        var (lot, slots) = await LotWithSlotsAsync(NewManager());

        var hold = await PostAsync<object>($"/api/v1/slots/{slots[0].SlotCode}/hold?lotId={lot.Id}", new { plateNumber = Plate }, NewUser());

        hold.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        var slotStatus = await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slots[0].Id).Select(s => s.Status).SingleAsync());
        slotStatus.Should().Be(SlotStatus.Available);
    }

    // ── H3 + L21, M28: plate numbers and lot id on slot payloads ───────

    [Fact]
    public async Task PublicSlotReads_DoNotShowThePlateNumber_ButCarryTheLotId()
    {
        var manager = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(manager);
        (await SetStatusAsync(lot.Id, slots[0].SlotCode, (int)SlotStatus.Occupied, NewAdmin())).Status.Should().Be(HttpStatusCode.OK);

        var anonymousList = await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}");
        anonymousList.Status.Should().Be(HttpStatusCode.OK, anonymousList.Body);
        anonymousList.Body.Should().NotContain(Plate).And.NotContain("currentPlateNumber");
        anonymousList.Data!.Single().GetProperty("parkingLotId").GetGuid().Should().Be(lot.Id);

        var asUser = await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}", NewUser());
        asUser.Body.Should().NotContain(Plate);

        var byFloorNumber = await GetAsync<List<JsonElement>>($"/api/v1/slots/floor-number/0?lotId={lot.Id}");
        byFloorNumber.Body.Should().NotContain(Plate);

        var byFloor = await GetAsync<List<JsonElement>>($"/api/v1/slots/floor/{slots[0].FloorId}");
        byFloor.Status.Should().Be(HttpStatusCode.OK, byFloor.Body);
        byFloor.Body.Should().NotContain(Plate);

        var anonymousDetail = await GetAsync<JsonElement>($"{Base}/{lot.Id}/slots/{slots[0].Id}");
        anonymousDetail.Status.Should().Be(HttpStatusCode.OK, anonymousDetail.Body);
        anonymousDetail.Body.Should().NotContain(Plate);
    }

    [Fact]
    public async Task LotStaff_StillSeeThePlateNumber_OnTheirOwnLot()
    {
        var manager = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(manager);
        var staff = NewStaff();
        await OnDutyAsync(lot.Id, staff, manager);
        (await SetStatusAsync(lot.Id, slots[0].SlotCode, (int)SlotStatus.Occupied, NewAdmin())).Status.Should().Be(HttpStatusCode.OK);

        (await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}", manager)).Body.Should().Contain(Plate);
        (await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}", staff)).Body.Should().Contain(Plate);
        (await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}", NewAdmin())).Body.Should().Contain(Plate);
        (await GetAsync<JsonElement>($"{ManagerBase}/{lot.Id}/slots/{slots[0].Id}", manager)).Body.Should().Contain(Plate);

        // Staff of another lot and the owner of another lot do not
        var otherOwner = NewManager();
        var otherLot = await CreateOkAsync(otherOwner);
        var otherStaff = NewStaff();
        await OnDutyAsync(otherLot.Id, otherStaff, otherOwner);
        (await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}", otherStaff)).Body.Should().NotContain(Plate);
        (await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Id}", otherOwner)).Body.Should().NotContain(Plate);
    }

    // ── M27: unknown lot on GET /slots ─────────────────────────────────

    [Theory]
    [InlineData("lot-central")]
    [InlineData("central")]
    [InlineData("no-such-lot-code")]
    [InlineData("8f0b5f8e-1d7c-4a3f-9f55-000000000001")]
    public async Task Slots_OfAnUnknownLot_Is404_InsteadOfAnotherLotsSlots(string lotId)
    {
        var result = await GetAsync<object>($"/api/v1/slots?lotId={lotId}");

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
    }

    [Fact]
    public async Task Slots_ByLotCode_StillWork()
    {
        var manager = NewManager();
        var (lot, _) = await LotWithSlotsAsync(manager);

        var byCode = await GetAsync<List<JsonElement>>($"/api/v1/slots?lotId={lot.Code}");

        byCode.Status.Should().Be(HttpStatusCode.OK, byCode.Body);
        byCode.Data!.Should().ContainSingle();
    }

    // ── H13 + N11: PATCH /slots/{code}/status ──────────────────────────

    [Fact]
    public async Task SlotStatus_OnlyStaffOfTheLot_TheLotOwner_OrAnAdmin_MayChangeIt()
    {
        var owner = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(owner);
        var code = slots[0].SlotCode;
        var otherOwner = NewManager();
        var otherLot = await CreateOkAsync(otherOwner);
        var otherStaff = NewStaff();
        await OnDutyAsync(otherLot.Id, otherStaff, otherOwner);
        var staff = NewStaff();
        await OnDutyAsync(lot.Id, staff, owner);

        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Occupied, otherStaff)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Occupied, otherOwner)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Occupied, NewStaff())).Status.Should().Be(HttpStatusCode.Forbidden, "a staff member on duty nowhere");
        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Occupied, NewUser())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slots[0].Id).Select(s => s.Status).SingleAsync()))
            .Should().Be(SlotStatus.Available);

        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Occupied, staff)).Status.Should().Be(HttpStatusCode.OK);
        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Available, owner)).Status.Should().Be(HttpStatusCode.OK);
        (await SetStatusAsync(lot.Id, code, (int)SlotStatus.Occupied, NewAdmin())).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SlotStatus_IgnoresReservedByFromTheBody_AndAuditsTheCaller()
    {
        var owner = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(owner);
        var staff = NewStaff();
        await OnDutyAsync(lot.Id, staff, owner);
        var victim = Guid.NewGuid();

        var result = await SetStatusAsync(lot.Id, slots[0].SlotCode, (int)SlotStatus.Reserved, staff,
            new { reservedByUserId = victim, reservedUntil = DateTime.UtcNow.AddDays(30) });

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var slot = await Factory.WithDbAsync(db => db.ParkingSlots.AsNoTracking().SingleAsync(s => s.Id == slots[0].Id));
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByUserId.Should().BeNull();
        slot.ReservedUntil.Should().BeNull();
        var history = await Factory.WithDbAsync(db => db.SlotStatusHistories.AsNoTracking()
            .Where(h => h.SlotId == slots[0].Id).OrderByDescending(h => h.ChangedAt).FirstAsync());
        history.TriggeredBy.Should().Be(staff.UserId.ToString());
    }

    [Fact]
    public async Task SlotStatus_CannotFreeASlotHeldByAConfirmedReservation()
    {
        var owner = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(owner);
        var start = DateTime.UtcNow.AddMinutes(5);
        var reservation = await ReserveAsync(NewUser(), lot.Id, slots[0].Id, start, start.AddHours(1));
        reservation.Status.Should().Be(HttpStatusCode.Created, reservation.Body);
        await Factory.WithDbAsync(async db =>
        {
            var entity = await db.Reservations.SingleAsync(r => r.Id == reservation.Data!.Id);
            entity.MarkAsConfirmed();
            return await db.SaveChangesAsync();
        });

        var free = await SetStatusAsync(lot.Id, slots[0].SlotCode, (int)SlotStatus.Available, owner);

        free.Status.Should().Be(HttpStatusCode.BadRequest, free.Body);
        free.ErrorCode.Should().Be("SLOT_HAS_ACTIVE_RESERVATION");
        (await Factory.WithDbAsync(db => db.ParkingSlots.Where(s => s.Id == slots[0].Id).Select(s => s.Status).SingleAsync()))
            .Should().Be(SlotStatus.Reserved);
    }

    // ── H14: GET / cancel reservation ──────────────────────────────────

    [Fact]
    public async Task ReservationDetail_IsVisibleToItsOwner_StaffOfItsLot_ItsLotOwner_AndAdmins_Only()
    {
        var owner = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(owner);
        var customer = NewUser();
        var reservation = (await ReserveAsync(customer, lot.Id, slots[0].Id, TomorrowAt(2), TomorrowAt(4))).Data!;
        var url = $"{ReservationsBase}/{reservation.Id}";
        var staff = NewStaff();
        await OnDutyAsync(lot.Id, staff, owner);
        var otherOwner = NewManager();
        var otherLot = await CreateOkAsync(otherOwner);
        var otherStaff = NewStaff();
        await OnDutyAsync(otherLot.Id, otherStaff, otherOwner);

        foreach (var allowed in new[] { customer, staff, owner, NewAdmin() })
        {
            var result = await GetAsync<ReservationData>(url, allowed);
            result.Status.Should().Be(HttpStatusCode.OK, $"{allowed.Role}: {result.Body}");
        }

        foreach (var denied in new[] { NewUser(), otherStaff, otherOwner, NewStaff() })
        {
            var result = await GetAsync<object>(url, denied);
            result.Status.Should().Be(HttpStatusCode.NotFound, $"{denied.Role}: {result.Body}");
        }
    }

    [Fact]
    public async Task CancelReservation_IsForItsOwner_ItsLotOwner_AndAdmins_NotForStaff()
    {
        var owner = NewManager();
        var (lot, slots) = await LotWithSlotsAsync(owner, 3);
        var staff = NewStaff();
        await OnDutyAsync(lot.Id, staff, owner);
        var otherOwner = NewManager();

        async Task<Guid> BookAsync(int slot) =>
            (await ReserveAsync(NewUser(), lot.Id, slots[slot].Id, TomorrowAt(2), TomorrowAt(4))).Data!.Id;

        var first = await BookAsync(0);
        (await PatchAsync<object>($"{ReservationsBase}/{first}/cancel", new { }, staff)).Status.Should().Be(HttpStatusCode.NotFound);
        (await PatchAsync<object>($"{ReservationsBase}/{first}/cancel", new { }, otherOwner)).Status.Should().Be(HttpStatusCode.NotFound);
        (await PatchAsync<object>($"{ReservationsBase}/{first}/cancel", new { }, NewUser())).Status.Should().Be(HttpStatusCode.NotFound);
        (await Factory.WithDbAsync(db => db.Reservations.Where(r => r.Id == first).Select(r => r.Status).SingleAsync()))
            .Should().Be(ReservationStatus.Pending);

        (await PatchAsync<object>($"{ReservationsBase}/{first}/cancel", new { }, owner)).Status.Should().Be(HttpStatusCode.OK);
        var second = await BookAsync(1);
        (await PatchAsync<object>($"{ReservationsBase}/{second}/cancel", new { }, NewAdmin())).Status.Should().Be(HttpStatusCode.OK);
    }

    // ── H1 + M30: legacy /staff-assignments routes ─────────────────────

    [Fact]
    public async Task LegacyAssignments_ListOnlyTheManagersOwnLots()
    {
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);
        var staff = NewStaff();
        await OnDutyAsync(lot.Id, staff, owner);
        var otherOwner = NewManager();
        var otherLot = await CreateOkAsync(otherOwner);
        var otherStaff = NewStaff();
        await OnDutyAsync(otherLot.Id, otherStaff, otherOwner);

        var foreign = await GetAsync<List<StaffAssignmentData>>($"{AssignmentsBase}?parkingLotId={otherLot.Id}", owner);
        foreign.Status.Should().Be(HttpStatusCode.Forbidden, foreign.Body);

        var mine = await GetAsync<List<StaffAssignmentData>>($"{AssignmentsBase}?activeOnly=true", owner);
        mine.Status.Should().Be(HttpStatusCode.OK, mine.Body);
        mine.Data!.Should().Contain(a => a.StaffUserId == staff.UserId);
        mine.Data!.Should().OnlyContain(a => a.ParkingLotId == lot.Id);

        var asAdmin = await GetAsync<List<StaffAssignmentData>>($"{AssignmentsBase}?parkingLotId={otherLot.Id}", NewAdmin());
        asAdmin.Status.Should().Be(HttpStatusCode.OK);
        asAdmin.Data!.Should().Contain(a => a.StaffUserId == otherStaff.UserId);
    }

    [Fact]
    public async Task LegacyAssign_NeedsTheManagersOwnLot_AnActiveStaff_AndOneLotPerStaff()
    {
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);
        var otherOwner = NewManager();
        var otherLot = await CreateOkAsync(otherOwner);

        var free = NewStaff();
        var intoForeignLot = await PostAsync<object>($"{AssignmentsBase}/assign", new { staffUserId = free.UserId, parkingLotId = otherLot.Id }, owner);
        intoForeignLot.Status.Should().Be(HttpStatusCode.Forbidden, intoForeignLot.Body);

        var customer = NewUser();
        Factory.StaffDirectory.Add(customer.UserId, "Khách", role: "User");
        var notStaff = await PostAsync<object>($"{AssignmentsBase}/assign", new { staffUserId = customer.UserId, parkingLotId = lot.Id }, owner);
        notStaff.Status.Should().Be(HttpStatusCode.BadRequest, notStaff.Body);
        notStaff.Body.Should().Contain("STAFF_NOT_ELIGIBLE");

        var busy = NewStaff();
        await OnDutyAsync(otherLot.Id, busy, otherOwner);
        var taken = await PostAsync<object>($"{AssignmentsBase}/assign", new { staffUserId = busy.UserId, parkingLotId = lot.Id }, owner);
        taken.Status.Should().Be(HttpStatusCode.BadRequest, taken.Body);
        taken.Body.Should().Contain("STAFF_ALREADY_ASSIGNED");

        var ok = await PostAsync<StaffAssignmentData>($"{AssignmentsBase}/assign", new { staffUserId = free.UserId, parkingLotId = lot.Id }, owner);
        ok.Status.Should().Be(HttpStatusCode.OK, ok.Body);
        ok.Data!.ParkingLotId.Should().Be(lot.Id);
        ok.Data.Id.Should().NotBeEmpty();

        var activeAt = await Factory.WithDbAsync(db => db.StaffAssignments
            .Where(a => a.StaffUserId == busy.UserId && a.IsActive).Select(a => a.ParkingLotId).ToListAsync());
        activeAt.Should().Equal(otherLot.Id);
    }

    [Fact]
    public async Task LegacyTransfer_NeedsBothLotsToBelongToTheManager_AndMovesInOneStep()
    {
        var owner = NewManager();
        var lotA = await CreateOkAsync(owner);
        var lotB = await CreateOkAsync(owner);
        var otherOwner = NewManager();
        var foreignLot = await CreateOkAsync(otherOwner);
        var mine = NewStaff();
        await OnDutyAsync(lotA.Id, mine, owner);
        var theirs = NewStaff();
        await OnDutyAsync(foreignLot.Id, theirs, otherOwner);

        var poach = await PostAsync<object>($"{AssignmentsBase}/transfer", new { staffUserId = theirs.UserId, targetLotId = lotA.Id }, owner);
        poach.Status.Should().Be(HttpStatusCode.Forbidden, poach.Body);

        var pushOut = await PostAsync<object>($"{AssignmentsBase}/transfer", new { staffUserId = mine.UserId, targetLotId = foreignLot.Id }, owner);
        pushOut.Status.Should().Be(HttpStatusCode.Forbidden, pushOut.Body);

        var move = await PostAsync<StaffAssignmentData>($"{AssignmentsBase}/transfer", new { staffUserId = mine.UserId, targetLotId = lotB.Id }, owner);
        move.Status.Should().Be(HttpStatusCode.OK, move.Body);

        var active = await Factory.WithDbAsync(db => db.StaffAssignments
            .Where(a => a.StaffUserId == mine.UserId && a.IsActive).Select(a => a.ParkingLotId).ToListAsync());
        active.Should().Equal(lotB.Id);
        var theirsActive = await Factory.WithDbAsync(db => db.StaffAssignments
            .Where(a => a.StaffUserId == theirs.UserId && a.IsActive).Select(a => a.ParkingLotId).ToListAsync());
        theirsActive.Should().Equal(foreignLot.Id);
    }

    [Fact]
    public async Task LegacyRevoke_NeedsTheAssignmentsLotToBelongToTheManager()
    {
        var owner = NewManager();
        var otherOwner = NewManager();
        var foreignLot = await CreateOkAsync(otherOwner);
        var theirs = NewStaff();
        await OnDutyAsync(foreignLot.Id, theirs, otherOwner);
        var assignmentId = await Factory.WithDbAsync(db => db.StaffAssignments
            .Where(a => a.StaffUserId == theirs.UserId && a.IsActive).Select(a => a.Id).SingleAsync());

        var revoke = await PostAsync<object>($"{AssignmentsBase}/{assignmentId}/revoke", new { note = "x" }, owner);

        revoke.Status.Should().Be(HttpStatusCode.Forbidden, revoke.Body);
        (await Factory.WithDbAsync(db => db.StaffAssignments.Where(a => a.Id == assignmentId).Select(a => a.IsActive).SingleAsync()))
            .Should().BeTrue();
        (await PostAsync<object>($"{AssignmentsBase}/{assignmentId}/revoke", new { note = "x" }, otherOwner)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task MyLots_ForAManager_ListsOnlyTheLotsTheyManage()
    {
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);
        var foreignLot = await CreateOkAsync(NewManager());

        var result = await GetAsync<MyLotsData>($"{AssignmentsBase}/my-lots", owner);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.AssignedLots.Select(l => l.LotId).Should().Contain(lot.Id).And.NotContain(foreignLot.Id);
        var asAdmin = await GetAsync<MyLotsData>($"{AssignmentsBase}/my-lots", NewAdmin());
        asAdmin.Data!.AssignedLots.Select(l => l.LotId).Should().Contain([lot.Id, foreignLot.Id]);
    }
}
