using FluentAssertions;
using MediatR;
using Moq;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Sensors;

/// <summary>
/// Tests for <see cref="SimulateSensorBatchHandler"/>.
/// </summary>
public class SimulateSensorBatchHandlerTests
{
    /// <summary>
    /// Verifies only the eligible unguarded slot is simulated, and the published payload names that slot.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task SimulateSensorBatchHandler_SelectsOnlyTheEligibleSlot()
    {
        var lot = ParkingLot.Create("LOT-SNS", "Sensor Lot", "Addr");
        var openFloor = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
        var maintFloor = ParkingFloor.Create(lot.Id, 1, "Maint", "M", "M", 3f);
        maintFloor.ChangeStatus(FloorStatus.Maintenance, "Maintenance", Guid.NewGuid());
        var zoneId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var inactiveSlot = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A01", 1, 0, 0, 0, 0);
        inactiveSlot.Delete(Guid.NewGuid());

        var maintFloorSlot = ParkingSlot.Create(lot.Id, maintFloor.Id, zoneId, "M-A01", 1, 0, 0, 0, 0);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(maintFloorSlot, maintFloor);

        var openHoldNullUntil = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A02", 2, 0, 0, 0, 0);
        openHoldNullUntil.UpdateStatus(SlotStatus.Available, null, Guid.NewGuid(), null);

        var openHoldFutureUntil = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A03", 3, 0, 0, 0, 0);
        openHoldFutureUntil.UpdateStatus(SlotStatus.Available, null, Guid.NewGuid(), now.AddMinutes(20));

        var expiredHoldSlot = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A04", 4, 0, 0, 0, 0);
        expiredHoldSlot.UpdateStatus(SlotStatus.Available, null, Guid.NewGuid(), now.AddMinutes(-20));

        var lotRepo = new Mock<IParkingLotRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        var assignRepo = new Mock<IStaffAssignmentRepository>();
        var publisher = new Mock<IMqttSensorPublisher>();
        var sender = new Mock<ISender>();

        lotRepo.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        slotRepo.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([inactiveSlot, maintFloorSlot, openHoldNullUntil, openHoldFutureUntil, expiredHoldSlot]);
        sender.Setup(s => s.Send(It.IsAny<ProcessSensorTelemetryCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SensorTelemetryProcessResult(true, false, "APPLIED", null));

        var handler = new SimulateSensorBatchHandler(
            lotRepo.Object,
            slotRepo.Object,
            new LotAccess(lotRepo.Object, assignRepo.Object),
            publisher.Object,
            sender.Object,
            TimeProvider.System);

        var result = await handler.Handle(
            new SimulateSensorBatchCommand(lot.Code, null, null, 10, null, new LotCaller(Guid.NewGuid(), true, false, false)),
            CancellationToken.None);

        result.SimulatedCount.Should().Be(1);
        result.Results[0].Payload.SlotCode.Should().Be("G-A04");
        publisher.Verify(p => p.PublishSensorTelemetryAsync(
            It.Is<SensorTelemetryPayload>(x => x.SlotCode == "G-A04"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
