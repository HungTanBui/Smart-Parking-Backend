using System.Net;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.ParkingStructure;

namespace SmartParking.Parking.Tests.Reservations;

public record ReservationData(Guid Id, string ReservationCode, Guid ParkingLotId, Guid SlotId, string SlotCode, string PlateNumber,
    string VehicleType, DateTime StartTime, DateTime EndTime, DateTime HoldExpiresAt, int RemainingHoldSeconds, string Status,
    long TotalAmount, DateTime? ConfirmedAt, DateTime? CancelledAt, string? ParkingLotName);

public record ReservationPage(List<ReservationData> Items, int Page, int PageSize, int TotalCount);

/// <summary>
/// End-to-end reservation API on the LocalDB test database: booking history of the current user.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ReservationsApiTests : ParkingApiTestBase
{
    private const string ReservationsBase = "/api/v1/reservations";

    public ReservationsApiTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>A lot with one floor, one zone and <paramref name="slots"/> standard slots (G-A01…).</summary>
    private async Task<(ParkingLotData Lot, List<SlotData> Slots)> LotWithSlotsAsync(int slots = 3)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var floor = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, manager)).Data!;
        var zone = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{floor.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, manager)).Data!;
        var bulk = (await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zone.Id}/slots/bulk", new { count = slots }, manager)).Data!;
        return (lot, bulk.Slots);
    }

    private Task<ApiResult<ReservationData>> ReserveAsync(TestUser user, Guid lotId, DateTime startUtc, DateTime endUtc, Guid? slotId = null, string plate = "51A-123.45") =>
        PostAsync<ReservationData>($"{ReservationsBase}/pending",
            new { parkingLotId = lotId, slotId, plateNumber = plate, vehicleType = "car4", startTime = startUtc, endTime = endUtc }, user);

    private static DateTime TomorrowAt(int hourUtc) => DateTime.UtcNow.Date.AddDays(1).AddHours(hourUtc);

    [Fact]
    public async Task Mine_ReturnsOnlyOwnReservations_NewestFirst_WithFiltersAndLotName()
    {
        var (lot, _) = await LotWithSlotsAsync();
        var me = NewUser();
        var someoneElse = NewUser();

        var first = (await ReserveAsync(me, lot.Id, TomorrowAt(2), TomorrowAt(4))).Data!;
        (await PatchAsync<object>($"{ReservationsBase}/{first.Id}/cancel", new { }, me)).Status.Should().Be(HttpStatusCode.OK);
        var second = await ReserveAsync(me, lot.Id, TomorrowAt(5), TomorrowAt(6));
        second.Status.Should().Be(HttpStatusCode.Created, second.Body);
        (await ReserveAsync(someoneElse, lot.Id, TomorrowAt(7), TomorrowAt(8))).Status.Should().Be(HttpStatusCode.Created);

        var all = await GetAsync<ReservationPage>($"{ReservationsBase}/mine", me);
        all.Status.Should().Be(HttpStatusCode.OK, all.Body);
        all.Data!.TotalCount.Should().Be(2);
        all.Data.Items.Select(r => r.Id).Should().Equal(second.Data!.Id, first.Id);
        all.Data.Items.Should().OnlyContain(r => r.ParkingLotName == lot.Name);
        all.Data.Items[1].CancelledAt.Should().NotBeNull();

        var cancelled = await GetAsync<ReservationPage>($"{ReservationsBase}/mine?status=Cancelled", me);
        cancelled.Data!.Items.Should().ContainSingle().Which.Id.Should().Be(first.Id);

        var byCode = await GetAsync<ReservationPage>($"{ReservationsBase}/mine?search={second.Data.ReservationCode}", me);
        byCode.Data!.Items.Should().ContainSingle().Which.Id.Should().Be(second.Data.Id);
    }

    private Task<ApiResult<object>> SetSlotStatusAsync(Guid lotId, string code, int status) =>
        PatchAsync<object>($"/api/v1/slots/{code}/status?lotId={lotId}", new { status, plateNumber = "51K12345" }, NewAdmin());

    [Fact]
    public async Task FutureBooking_DoesNotLockTheSlotNow_AndIgnoresTheCarParkedThereNow()
    {
        var (lot, slots) = await LotWithSlotsAsync(2);
        var occupied = slots[0];
        var free = slots[1];
        (await SetSlotStatusAsync(lot.Id, occupied.SlotCode, 2)).Status.Should().Be(HttpStatusCode.OK);

        // A car is parked on the slot now, but it will have left by tomorrow.
        var tomorrow = await ReserveAsync(NewUser(), lot.Id, TomorrowAt(2), TomorrowAt(4), occupied.Id);
        tomorrow.Status.Should().Be(HttpStatusCode.Created, tomorrow.Body);

        // Booking the free slot for tomorrow must not stop someone else using it right now.
        (await ReserveAsync(NewUser(), lot.Id, TomorrowAt(2), TomorrowAt(4), free.Id)).Status.Should().Be(HttpStatusCode.Created);
        var now = await ReserveAsync(NewUser(), lot.Id, DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddMinutes(65), free.Id);
        now.Status.Should().Be(HttpStatusCode.Created, now.Body);
    }

    [Fact]
    public async Task BookingThatStartsNow_StillNeedsTheSlotFree_AndOverlapsAreRejected()
    {
        var (lot, slots) = await LotWithSlotsAsync(1);
        var slot = slots[0];

        (await ReserveAsync(NewUser(), lot.Id, TomorrowAt(2), TomorrowAt(4), slot.Id)).Status.Should().Be(HttpStatusCode.Created);
        var overlap = await ReserveAsync(NewUser(), lot.Id, TomorrowAt(3), TomorrowAt(5), slot.Id);
        overlap.Status.Should().Be(HttpStatusCode.BadRequest);
        overlap.ErrorCode.Should().Be("SLOT_TIME_CONFLICT");

        (await SetSlotStatusAsync(lot.Id, slot.SlotCode, 2)).Status.Should().Be(HttpStatusCode.OK);
        var startsNow = await ReserveAsync(NewUser(), lot.Id, DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddMinutes(65), slot.Id);
        startsNow.Status.Should().Be(HttpStatusCode.BadRequest);
        startsNow.ErrorCode.Should().Be("SLOT_NOT_AVAILABLE");
    }

    [Fact]
    public async Task MonthlyBooking_KeepsTheSlotForACalendarMonth_AtTheMonthlyFee()
    {
        var (lot, slots) = await LotWithSlotsAsync(1);
        var start = new DateTime(2027, 1, 31, 1, 0, 0, DateTimeKind.Utc);

        // The client's EndTime is ignored: the server owns the one-month window.
        var monthly = await PostAsync<ReservationData>($"{ReservationsBase}/pending", new
        {
            parkingLotId = lot.Id, slotId = slots[0].Id, plateNumber = "51K-999.88", vehicleType = "car4",
            startTime = start, endTime = start.AddHours(1), bookingType = "monthly"
        }, NewUser());

        monthly.Status.Should().Be(HttpStatusCode.Created, monthly.Body);
        monthly.Data!.EndTime.Should().Be(new DateTime(2027, 2, 28, 1, 0, 0, DateTimeKind.Utc));
        monthly.Data.TotalAmount.Should().Be(1_600_000);
        monthly.Body.Should().Contain("\"bookingType\":\"Monthly\"");

        var midMonth = await ReserveAsync(NewUser(), lot.Id, start.AddDays(10), start.AddDays(10).AddHours(2), slots[0].Id);
        midMonth.Status.Should().Be(HttpStatusCode.BadRequest);
        midMonth.ErrorCode.Should().Be("SLOT_TIME_CONFLICT");
    }

    [Fact]
    public async Task UnknownBookingType_IsRejected()
    {
        var (lot, _) = await LotWithSlotsAsync(1);
        var result = await PostAsync<object>($"{ReservationsBase}/pending", new
        {
            parkingLotId = lot.Id, plateNumber = "51A-123.45", startTime = TomorrowAt(2), endTime = TomorrowAt(3), bookingType = "yearly"
        }, NewUser());

        result.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Mine_CapsPageSize_AndRequiresSignIn()
    {
        var page = await GetAsync<ReservationPage>($"{ReservationsBase}/mine?page=0&pageSize=500", NewUser());
        page.Status.Should().Be(HttpStatusCode.OK, page.Body);
        page.Data!.Page.Should().Be(1);
        page.Data.PageSize.Should().Be(50);

        (await Client.GetAsync($"{ReservationsBase}/mine")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
