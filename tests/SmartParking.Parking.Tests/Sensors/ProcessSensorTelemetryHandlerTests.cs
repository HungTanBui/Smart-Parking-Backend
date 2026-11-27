using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Sensors;

/// <summary>
/// Tests for <see cref="ProcessSensorTelemetryHandler"/>.
/// </summary>
public class ProcessSensorTelemetryHandlerTests
{
    /// <summary>
    /// Verifies telemetry feed recording is skipped when disabled, an unknown-code event reports an invalid outcome,
    /// and each guard path returns its observable reason while a clean event is applied.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ProcessSensorTelemetryHandler_RecordsFeedAndReportsGuardOutcomes()
    {
        var lot = ParkingLot.Create("LOT-SNS", "Sensor Lot", "Addr");
        var openFloor = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
        var maintFloor = ParkingFloor.Create(lot.Id, 1, "Maint", "M", "M", 3f);
        maintFloor.ChangeStatus(FloorStatus.Maintenance, "Maintenance", Guid.NewGuid());
        var zoneId = Guid.NewGuid();

        var inactiveSlot = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A01", 1, 0, 0, 0, 0);
        inactiveSlot.Delete(Guid.NewGuid());

        var maintFloorSlot = ParkingSlot.Create(lot.Id, maintFloor.Id, zoneId, "M-A01", 1, 0, 0, 0, 0);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(maintFloorSlot, maintFloor);

        var lotRepo = new Mock<IParkingLotRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        var sender = new Mock<ISender>();
        var feed = new Mock<ISensorTelemetryFeed>();

        lotRepo.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        slotRepo.Setup(r => r.GetSlotsOfLotAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlotDto.From(inactiveSlot));

        var handler = new ProcessSensorTelemetryHandler(
            lotRepo.Object,
            slotRepo.Object,
            sender.Object,
            TimeProvider.System,
            NullLogger<ProcessSensorTelemetryHandler>.Instance,
            telemetryFeed: feed.Object);

        var skipped = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("", null, null, "", false), RecordTelemetryEvent: false),
            CancellationToken.None);
        skipped.Reason.Should().Be("INVALID_SLOT_CODE");
        feed.Verify(f => f.Record(It.IsAny<SensorTelemetryEventLogDto>()), Times.Never);

        var invalid = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("", null, null, "", false), Source: "", Topic: null, RecordTelemetryEvent: true),
            CancellationToken.None);
        invalid.Reason.Should().Be("INVALID_SLOT_CODE");
        feed.Verify(f => f.Record(It.IsAny<SensorTelemetryEventLogDto>()), Times.Once);

        var orphanSlot = ParkingSlot.Create(Guid.NewGuid(), openFloor.Id, zoneId, "ORPHAN-01", 1, 0, 0, 0, 0);
        slotRepo.Setup(r => r.CountByCodeAsync("ORPHAN-01", It.IsAny<CancellationToken>())).ReturnsAsync(1);
        slotRepo.Setup(r => r.GetByCodeAsync("ORPHAN-01", It.IsAny<CancellationToken>())).ReturnsAsync(orphanSlot);
        lotRepo.Setup(r => r.GetSummaryAsync(orphanSlot.ParkingLotId, It.IsAny<CancellationToken>())).ReturnsAsync((ParkingLot?)null);
        var orphanResult = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-1", null, null, "ORPHAN-01", true), Source: "API", Topic: "custom/topic"),
            CancellationToken.None);
        orphanResult.Reason.Should().Be("APPLIED");

        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "G-A01", It.IsAny<CancellationToken>())).ReturnsAsync(inactiveSlot);
        var inactiveResult = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "G-A01", true)),
            CancellationToken.None);
        inactiveResult.Reason.Should().Be("SLOT_OR_FLOOR_UNDER_MAINTENANCE");

        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "M-A01", It.IsAny<CancellationToken>())).ReturnsAsync(maintFloorSlot);
        var maintFloorExitResult = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "M-A01", false)),
            CancellationToken.None);
        maintFloorExitResult.Reason.Should().Be("IDEMPOTENT_NO_OP");

        var reservedIndefinite = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-R01", 5, 0, 0, 0, 0);
        reservedIndefinite.UpdateStatus(SlotStatus.Reserved, "51A-111.11", Guid.NewGuid(), null);
        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "G-R01", It.IsAny<CancellationToken>())).ReturnsAsync(reservedIndefinite);
        var indefiniteResult = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "G-R01", true)),
            CancellationToken.None);
        indefiniteResult.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_RESERVATION");

        var unownedReserved = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-R02", 6, 0, 0, 0, 0);
        unownedReserved.UpdateStatus(SlotStatus.Reserved, null, null, null);
        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "G-R02", It.IsAny<CancellationToken>())).ReturnsAsync(unownedReserved);
        sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlotDto.From(unownedReserved));
        var appliedResult = await handler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "G-R02", true)),
            CancellationToken.None);
        appliedResult.Reason.Should().Be("APPLIED");
        appliedResult.Applied.Should().BeTrue();
        sender.Verify(s => s.Send(
            It.Is<UpdateSlotStatusCommand>(c => c.SlotCode == unownedReserved.Id.ToString() && c.NewStatus == SlotStatus.Occupied),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
