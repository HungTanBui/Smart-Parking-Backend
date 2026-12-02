using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Features.Dashboard;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Tests.Application.Commands;

/// <summary>
/// Tests for <see cref="GetLotDashboardHandler"/>.
/// </summary>
public class GetLotDashboardHandlerTests
{
    /// <summary>
    /// Verifies <see cref="GetLotDashboardHandler"/> reconciles live bookings and slot statuses into the occupancy counts,
    /// covering empty booking slot ids, expired/duplicate bookings, reserved precedence, maintenance, unavailable, and empty floors.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotDashboardHandler_ReconcilesBookingsAndSlotStatuses()
    {
        var lot = ParkingLot.Create("LOT-DASH", "Dashboard Lot", "123 Street", 2);
        var floorWithSlots = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
        var emptyFloor = ParkingFloor.Create(lot.Id, 1, "Empty", "F1", "1", 3f);
        var zoneId = Guid.NewGuid();

        var now = DateTime.UtcNow;
        var slotReservedInDb = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A01", 1, 0, 0, 0, 0);
        slotReservedInDb.MarkAsReserved(Guid.NewGuid(), "51A-111.11", now.AddMinutes(30));

        var slotMaint = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A02", 2, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Maintenance);
        var slotUnavail = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A03", 3, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Unavailable);
        var slotAvailable = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A04", 4, 0, 0, 0, 0);

        var lotsMock = new Mock<IParkingLotRepository>();
        var floorsMock = new Mock<IParkingFloorRepository>();
        var slotsMock = new Mock<IParkingSlotRepository>();
        var pricingMock = new Mock<ILotPricingRepository>();
        var bookingsMock = new Mock<ILotBookingSnapshotGateway>();

        lotsMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        floorsMock.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([floorWithSlots, emptyFloor]);
        slotsMock.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([slotReservedInDb, slotMaint, slotUnavail, slotAvailable]);
        slotsMock.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        pricingMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        bookingsMock.Setup(b => b.GetLiveSlotBookingsAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LiveSlotBookingSnapshot(Guid.Empty, "Confirmed", now.AddMinutes(-5), now.AddHours(1), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Confirmed", now.AddHours(-2), now.AddMinutes(-1), now.AddMinutes(-10)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Pending", now.AddMinutes(5), now.AddHours(1), now.AddMinutes(-5)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Cancelled", now.AddMinutes(5), now.AddHours(1), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotReservedInDb.Id, "Confirmed", now.AddHours(1), now.AddHours(2), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotReservedInDb.Id, "Confirmed", now.AddHours(3), now.AddHours(4), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Pending", now.AddMinutes(10), now.AddHours(1), now.AddMinutes(15)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Confirmed", now.AddMinutes(-5), now.AddHours(1), now.AddMinutes(10))
            ]);

        var handler = new GetLotDashboardHandler(
            lotsMock.Object, floorsMock.Object, slotsMock.Object, pricingMock.Object, bookingsMock.Object);

        var result = await handler.Handle(new GetLotDashboardQuery(lot.Id, null, null), CancellationToken.None);

        result.Occupancy.Maintenance.Should().Be(1);
        result.Occupancy.Unavailable.Should().Be(1);
        result.Occupancy.Reserved.Should().Be(1);
        result.Occupancy.Occupied.Should().Be(1);
        result.Floors.Should().Contain(f => f.FloorId == emptyFloor.Id && f.OccupancyRate == 0);
        result.Heatmap.Should().NotBeNull();
        result.Heatmap!.WeekdayHourly.Should().HaveCount(7);
        result.Heatmap!.WeekdayHourly.Should().OnlyContain(row => row.HourlyCheckIns.Count == 24);
        result.Heatmap!.Zones.Should().ContainSingle(z => z.ZoneId == zoneId && z.ZoneCode == "A" && z.Occupied == 1 && z.Reserved == 1);
    }

    /// <summary>
    /// Verifies <see cref="GetLotDashboardHandler"/> builds temporal 7x24 heatmap rows and spatial zone/slot heatmaps
    /// with zone navigation names, slot check-in counts, and fallback zone codes.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotDashboardHandler_BuildsWeekdayHourlyAndSpatialHeatmap()
    {
        var lot = ParkingLot.Create("LOT-HEAT", "Heatmap Lot", "123 Street", 1);
        var floor = ParkingFloor.Create(lot.Id, 1, "Tầng 1", "T1", "1", 0f);
        var zoneA = ParkingZone.Create(lot.Id, floor.Id, "ZA", "Khu A");
        var zoneFallbackId = Guid.NewGuid();

        var slotWithZone = ParkingSlot.Create(lot.Id, floor.Id, zoneA.Id, "1-ZA01", 1, 0, 0, 0, 0, SlotType.EV, isNearElevator: true, row: 0, col: 1);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slotWithZone, zoneA);

        var slotNoNav = ParkingSlot.Create(lot.Id, floor.Id, zoneFallbackId, "NOZONE", 2, 0, 0, 0, 0, SlotType.Standard, isNearElevator: false);

        var hist1 = SlotStatusHistory.Create(slotWithZone.Id, SlotStatus.Available, SlotStatus.Occupied, "CheckIn", "Staff");
        var hist2 = SlotStatusHistory.Create(slotWithZone.Id, SlotStatus.Available, SlotStatus.Occupied, "CheckIn", "Staff");
        var vnNow = DateTime.SpecifyKind(hist1.ChangedAt, DateTimeKind.Utc) + TimeSpan.FromHours(7);
        var expectedIsoDay = ((int)vnNow.DayOfWeek + 6) % 7;

        var lotsMock = new Mock<IParkingLotRepository>();
        var floorsMock = new Mock<IParkingFloorRepository>();
        var slotsMock = new Mock<IParkingSlotRepository>();
        var pricingMock = new Mock<ILotPricingRepository>();

        lotsMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        floorsMock.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync([floor]);
        slotsMock.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([slotWithZone, slotNoNav]);
        slotsMock.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([hist1, hist2]);
        pricingMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        var handler = new GetLotDashboardHandler(lotsMock.Object, floorsMock.Object, slotsMock.Object, pricingMock.Object);
        var result = await handler.Handle(new GetLotDashboardQuery(lot.Id, null, null), CancellationToken.None);

        var heatmap = result.Heatmap!;
        heatmap.WeekdayHourly[expectedIsoDay].HourlyCheckIns[vnNow.Hour].Should().Be(2);
        heatmap.Zones.Should().HaveCount(2);
        heatmap.Zones.Should().Contain(z => z.ZoneId == zoneA.Id && z.ZoneCode == "ZA" && z.ZoneName == "Khu A" && z.CheckIns == 2);
        heatmap.Zones.Should().Contain(z => z.ZoneId == zoneFallbackId && z.ZoneCode == "Z" && z.ZoneName == "Khu Z" && z.CheckIns == 0);
        heatmap.Slots.Should().Contain(s => s.SlotId == slotWithZone.Id && s.CheckIns == 2 && s.IsNearElevator && s.Row == 0 && s.Col == 1);
    }

    /// <summary>
    /// Verifies <see cref="GetLotDashboardQueryValidator"/> accepts single-day, quarter, and full leap-year spans up to 366 days,
    /// while rejecting spans exceeding 366 days or inverted bounds.
    /// </summary>
    [Fact]
    public void GetLotDashboardQueryValidator_SupportsUpToFullYearAndRejectsExcessiveOrInvertedRanges()
    {
        var validator = new GetLotDashboardQueryValidator();
        var lotId = Guid.NewGuid();

        validator.Validate(new GetLotDashboardQuery(lotId, new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 20))).IsValid.Should().BeTrue();
        validator.Validate(new GetLotDashboardQuery(lotId, new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31))).IsValid.Should().BeTrue();
        validator.Validate(new GetLotDashboardQuery(lotId, new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31))).IsValid.Should().BeTrue();

        var tooLong = validator.Validate(new GetLotDashboardQuery(lotId, new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1)));
        tooLong.IsValid.Should().BeFalse();

        var inverted = validator.Validate(new GetLotDashboardQuery(lotId, new DateOnly(2026, 11, 21), new DateOnly(2026, 11, 20)));
        inverted.IsValid.Should().BeFalse();
    }
}
