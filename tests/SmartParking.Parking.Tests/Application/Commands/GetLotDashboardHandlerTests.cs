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
    }
}
