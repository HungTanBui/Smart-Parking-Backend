using MediatR;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Sensors;

public class SensorUseCaseEdgeCaseTests
{
    /// <summary>Checks auto simulation uses a single eligible slot, toggles occupancy and delegates the event.</summary>
    /// <param name="status">The initial slot status.</param>
    /// <param name="expectedOccupied">The emitted occupancy value.</param>
    /// <returns>The tick assertion task.</returns>
    [Theory]
    [InlineData(SlotStatus.Available, true)]
    [InlineData(SlotStatus.Occupied, false)]
    public async Task AutoTick_EligibleSlot_PublishesToggledTelemetry(SlotStatus status, bool expectedOccupied)
    {
        var lot = ParkingLot.Create("lot", "Lot", "Address");
        var slot = ParkingSlot.Create(lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A1", 1, 0, 0, 0, 0);
        if (status != SlotStatus.Available) slot.UpdateStatus(status);
        var lots = new Mock<IParkingLotRepository>(); var slots = new Mock<IParkingSlotRepository>();
        var publisher = new Mock<IMqttSensorPublisher>(); var sender = new Mock<ISender>();
        lots.Setup(r => r.GetByCodeAsync("lot", It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        slots.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<ParkingSlot> { slot });
        var result = await new RunAutoSimulationTickHandler(lots.Object, slots.Object, publisher.Object, sender.Object, TimeProvider.System).Handle(new("lot"), default);
        result.Should().BeTrue();
        publisher.Verify(p => p.PublishSensorTelemetryAsync(It.Is<SensorTelemetryPayload>(p => p.LotId == lot.Id && p.SlotCode == slot.SlotCode && p.Occupied == expectedOccupied && p.SensorId == "SNS-A1" && p.DistanceCm == (expectedOccupied ? 36d : 210d)), It.IsAny<CancellationToken>()), Times.Once);
        sender.Verify(s => s.Send(It.Is<ProcessSensorTelemetryCommand>(c => c.Source == "AUTO_SIM" && c.Payload.Occupied == expectedOccupied && c.Topic == "smartparking/lots/lot/slots/A1/sensor"), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Checks guarded slots cannot be toggled by background simulation.</summary>
    /// <param name="status">The guarded status.</param>
    /// <returns>The tick assertion task.</returns>
    [Theory]
    [InlineData(SlotStatus.Reserved)]
    [InlineData(SlotStatus.Maintenance)]
    [InlineData(SlotStatus.Unavailable)]
    public async Task AutoTick_GuardedSlot_DoesNotPublishOrDelegate(SlotStatus status)
    {
        var lot = ParkingLot.Create("lot", "Lot", "Address");
        var slot = ParkingSlot.Create(lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A1", 1, 0, 0, 0, 0);
        slot.UpdateStatus(status);
        var lots = new Mock<IParkingLotRepository>(); var slots = new Mock<IParkingSlotRepository>(); var publisher = new Mock<IMqttSensorPublisher>(); var sender = new Mock<ISender>();
        lots.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<ParkingLot> { lot });
        slots.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<ParkingSlot> { slot });
        (await new RunAutoSimulationTickHandler(lots.Object, slots.Object, publisher.Object, sender.Object, TimeProvider.System).Handle(new(), default)).Should().BeFalse();
        publisher.VerifyNoOtherCalls(); sender.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Verifies that default lot resolution for sensor simulation ignores inactive lots.
    /// </summary>
    /// <returns>The tick assertion task.</returns>
    [Fact]
    public async Task AutoTick_WhenOnlyInactiveLotsExist_ReturnsFalseWithoutSelectingInactiveLot()
    {
        var inactiveLot = ParkingLot.Create("lot-off", "Inactive Lot", "Address");
        inactiveLot.Deactivate(Guid.NewGuid());
        var lots = new Mock<IParkingLotRepository>();
        lots.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<ParkingLot> { inactiveLot });
        var slots = new Mock<IParkingSlotRepository>();
        var publisher = new Mock<IMqttSensorPublisher>();
        var sender = new Mock<ISender>();

        var result = await new RunAutoSimulationTickHandler(lots.Object, slots.Object, publisher.Object, sender.Object, TimeProvider.System)
            .Handle(new RunAutoSimulationTickCommand(), default);

        result.Should().BeFalse();
        slots.Verify(s => s.GetSlotsOfLotAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
