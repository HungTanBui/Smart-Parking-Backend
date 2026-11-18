using System.Net;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Parking.API.BackgroundServices;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Messaging.Mqtt;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.ParkingStructure;

namespace SmartParking.Parking.Tests.Sensors;

/// <summary>
/// Unit tests covering MQTT topic parsing, sensor telemetry processing, cross-service Booking/Session guards,
/// Safety Switch behavior, and EMQX client status controls.
/// </summary>
public sealed class SensorTelemetryUnitTests
{
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<ILotStatusChangedNotifier> _notifierMock = new();
    private readonly FakeTimeProvider _clock = new();

    private ProcessSensorTelemetryHandler CreateHandler() => new(
        _lotRepoMock.Object,
        _slotRepoMock.Object,
        _pricingRepoMock.Object,
        _senderMock.Object,
        _clock,
        NullLogger<ProcessSensorTelemetryHandler>.Instance,
        _notifierMock.Object);

    private static (ParkingLot Lot, ParkingFloor Floor, ParkingSlot Slot) CreateSampleSlot(
        SlotStatus status = SlotStatus.Available,
        string? plateNumber = null,
        Guid? reservedBy = null,
        DateTime? reservedUntil = null,
        FloorStatus floorStatus = FloorStatus.Open)
    {
        var lot = ParkingLot.Create("bai-xe-nguyen-hue", "Bãi xe Nguyễn Huệ", "332 Tô Hiến Thành");
        var floor = ParkingFloor.Create(lot.Id, 0, "Tầng trệt", "G", "G", 0f);
        if (floorStatus == FloorStatus.Maintenance)
        {
            floor.ChangeStatus(FloorStatus.Maintenance, "Bảo trì", Guid.NewGuid());
        }

        var slot = ParkingSlot.Create(lot.Id, floor.Id, Guid.NewGuid(), "G-A01", 1, 0, 0, 0, 0);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(slot, floor);

        if (status == SlotStatus.Reserved && reservedBy.HasValue && reservedUntil.HasValue)
        {
            slot.MarkAsReserved(reservedBy.Value, plateNumber, reservedUntil.Value);
        }
        else if (status != SlotStatus.Available)
        {
            slot.UpdateStatus(status, plateNumber, reservedBy, reservedUntil);
        }

        return (lot, floor, slot);
    }

    private static ParkingSlotDto ToDto(ParkingSlot slot, SlotStatus? overrideStatus = null) => new(
        slot.Id,
        slot.SlotCode,
        slot.FloorId,
        slot.ZoneId,
        "A",
        "Khu A",
        slot.SlotNumber,
        overrideStatus ?? slot.Status,
        slot.SlotType,
        slot.IsNearElevator,
        slot.PositionX,
        slot.PositionY,
        slot.PositionZ,
        slot.RotationY,
        null,
        slot.ReservedByUserId,
        slot.ReservedUntil,
        slot.LastStatusChangedAt,
        slot.PendingStatus,
        slot.Row,
        slot.Col,
        slot.Orientation,
        slot.Width,
        slot.Height,
        slot.ParkingLotId);

    [Fact]
    public void ParseTelemetryMessage_ShouldExtractLotAndSlotFromTopic_AndRejectMissingOccupied()
    {
        var valid = MqttSensorSubscriberWorker.ParseTelemetryMessage(
            "smartparking/lots/bai-xe-nguyen-hue/slots/g-a01/sensor",
            """{"occupied":true,"distanceCm":42.5,"batteryPercent":94}""");

        valid.Should().NotBeNull();
        valid!.LotCode.Should().Be("bai-xe-nguyen-hue");
        valid.SlotCode.Should().Be("G-A01");
        valid.SensorId.Should().Be("SNS-G-A01");
        valid.Occupied.Should().BeTrue();
        valid.DistanceCm.Should().Be(42.5);
        valid.BatteryPercent.Should().Be(94);

        MqttSensorSubscriberWorker.ParseTelemetryMessage("smartparking/lots/a/slots/G-A01/sensor", "{}").Should().BeNull();
        MqttSensorSubscriberWorker.ParseTelemetryMessage("smartparking/lots/a/slots/G-A01/sensor", "{bad-json").Should().BeNull();
        MqttSensorSubscriberWorker.ParseTelemetryMessage("wrong/topic", """{"occupied":true}""").Should().BeNull();
    }

    [Fact]
    public async Task ProcessTelemetry_WhenAvailableBecomesOccupied_ShouldUpdateSlotCapacityAndPricing()
    {
        var (lot, floor, slot) = CreateSampleSlot(SlotStatus.Available);
        _lotRepoMock.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetByCodeInLotAsync(lot.Id, slot.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>())).ReturnsAsync([slot]);
        _senderMock
            .Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ParkingSlotDto>, CancellationToken>((cmd, _) =>
            {
                var c = (UpdateSlotStatusCommand)cmd;
                slot.UpdateStatus(c.NewStatus, c.PlateNumber);
            })
            .ReturnsAsync(() => ToDto(slot, SlotStatus.Occupied));

        var handler = CreateHandler();
        var payload = new SensorTelemetryPayload("SNS-G-A01", lot.Code, null, slot.SlotCode, true, 39.5, 97);

        var result = await handler.Handle(new ProcessSensorTelemetryCommand(payload), CancellationToken.None);

        result.Applied.Should().BeTrue();
        result.Guarded.Should().BeFalse();
        result.Reason.Should().Be("APPLIED");
        result.UpdatedSlot!.Status.Should().Be(SlotStatus.Occupied);
        _senderMock.Verify(
            s => s.Send(
                It.Is<UpdateSlotStatusCommand>(c =>
                    c.NewStatus == SlotStatus.Occupied &&
                    c.Caller == null &&
                    c.Reason!.Contains("SNS-G-A01")),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _notifierMock.Verify(
            n => n.NotifyFloorCapacityChangedAsync(floor.Id, 0, 1, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcessTelemetry_WhenSlotHasActiveBookingReservation_ShouldGuardBothTrueAndFalse(bool sensorOccupied)
    {
        var (lot, _, slot) = CreateSampleSlot(
            SlotStatus.Reserved,
            plateNumber: "51H-123.45",
            reservedBy: Guid.NewGuid(),
            reservedUntil: _clock.GetUtcNow().UtcDateTime.AddMinutes(30));

        _lotRepoMock.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetByCodeInLotAsync(lot.Id, slot.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateHandler().Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-G-A01", lot.Code, null, slot.SlotCode, sensorOccupied)),
            CancellationToken.None);

        result.Applied.Should().BeFalse();
        result.Guarded.Should().BeTrue();
        result.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_RESERVATION");
        _senderMock.Verify(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessTelemetry_WhenOccupiedWithActiveSessionPlate_ShouldGuardExitSignal()
    {
        var (lot, _, slot) = CreateSampleSlot(SlotStatus.Occupied, plateNumber: "51K-888.88");
        _lotRepoMock.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetByCodeInLotAsync(lot.Id, slot.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateHandler().Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-G-A01", lot.Code, null, slot.SlotCode, false)),
            CancellationToken.None);

        result.Applied.Should().BeFalse();
        result.Guarded.Should().BeTrue();
        result.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_SESSION");
        _senderMock.Verify(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessTelemetry_WhenSameStateRepeated_ShouldBeIdempotentNoOp()
    {
        var (lot, _, slot) = CreateSampleSlot(SlotStatus.Occupied, plateNumber: null);
        _lotRepoMock.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetByCodeInLotAsync(lot.Id, slot.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateHandler().Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-G-A01", lot.Code, null, slot.SlotCode, true)),
            CancellationToken.None);

        result.Applied.Should().BeFalse();
        result.Guarded.Should().BeFalse();
        result.Reason.Should().Be("IDEMPOTENT_NO_OP");
        _senderMock.Verify(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessTelemetry_WhenSlotOrFloorUnderMaintenance_ShouldGuardWithoutChangingStatus()
    {
        var (lot, _, slot) = CreateSampleSlot(SlotStatus.Maintenance);
        _lotRepoMock.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetByCodeInLotAsync(lot.Id, slot.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateHandler().Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-G-A01", lot.Code, null, slot.SlotCode, false)),
            CancellationToken.None);

        result.Applied.Should().BeFalse();
        result.Guarded.Should().BeTrue();
        result.Reason.Should().Be("SLOT_OR_FLOOR_UNDER_MAINTENANCE");

        var (_, _, closedFloorSlot) = CreateSampleSlot(SlotStatus.Available, floorStatus: FloorStatus.Maintenance);
        _slotRepoMock.Setup(r => r.GetByCodeInLotAsync(It.IsAny<Guid>(), slot.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(closedFloorSlot);

        var floorResult = await CreateHandler().Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-G-A01", lot.Code, null, slot.SlotCode, true)),
            CancellationToken.None);

        floorResult.Guarded.Should().BeTrue();
        floorResult.Reason.Should().Be("SLOT_OR_FLOOR_UNDER_MAINTENANCE");
    }

    [Fact]
    public async Task MqttSensorService_WhenDisabled_ShouldTrackStatusAndClampAutoSimulationInterval()
    {
        var options = Options.Create(new MqttOptions
        {
            Enabled = false,
            Host = "emqx",
            Port = 1883,
            EnableAutoSimulation = false,
            AutoSimulationIntervalSeconds = 10
        });

        using var service = new MqttSensorService(options, NullLogger<MqttSensorService>.Instance);

        var published = await service.PublishSensorTelemetryAsync(
            new SensorTelemetryPayload("SNS-G-A01", "bai-xe-nguyen-hue", null, "G-A01", true));
        published.Should().BeFalse();

        service.RecordMessageReceived();
        var updated = service.ConfigureAutoSimulation(true, intervalSeconds: 999, lotCode: "bai-xe-nguyen-hue");

        updated.Enabled.Should().BeFalse();
        updated.IsConnected.Should().BeFalse();
        updated.AutoSimulationEnabled.Should().BeTrue();
        updated.AutoSimulationIntervalSeconds.Should().Be(300);
        updated.AutoSimulationLotCode.Should().Be("bai-xe-nguyen-hue");
        updated.MessagesProcessed.Should().Be(1);
        updated.LastMessageAtUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task SignalRNotifier_NotifyFloorCapacityChanged_ShouldBroadcastToGroupAndAll()
    {
        var hubMock = new Mock<IHubContext<ParkingHub, IParkingHubClient>>();
        var clientsMock = new Mock<IHubClients<IParkingHubClient>>();
        var proxyMock = new Mock<IParkingHubClient>();
        hubMock.Setup(h => h.Clients).Returns(clientsMock.Object);
        clientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(proxyMock.Object);
        clientsMock.Setup(c => c.All).Returns(proxyMock.Object);

        var notifier = new SignalRLotStatusChangedNotifier(hubMock.Object);
        var floorId = Guid.NewGuid();

        await notifier.NotifyFloorCapacityChangedAsync(floorId, 12, 20);

        clientsMock.Verify(c => c.Group($"floor_{floorId}"), Times.Once);
        proxyMock.Verify(p => p.FloorCapacityChanged(floorId, 12, 20), Times.Exactly(2));
    }

    [Fact]
    public async Task ConfigureAutoSimulation_WhenStaffOrManagerWithoutLot_ShouldThrowForbidden()
    {
        var lotRepo = new Mock<IParkingLotRepository>();
        var assignRepo = new Mock<IStaffAssignmentRepository>();
        var publisher = new Mock<IMqttSensorPublisher>();
        var handler = new ConfigureSensorAutoSimulationHandler(
            lotRepo.Object,
            new LotAccess(lotRepo.Object, assignRepo.Object),
            publisher.Object);

        var staffCaller = new LotCaller(Guid.NewGuid(), false, false, true);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            handler.Handle(new ConfigureSensorAutoSimulationCommand(true, 10, "lot-a", null, staffCaller), CancellationToken.None));

        var managerCaller = new LotCaller(Guid.NewGuid(), false, true, false);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            handler.Handle(new ConfigureSensorAutoSimulationCommand(true, 10, null, null, managerCaller), CancellationToken.None));
    }
}

/// <summary>
/// End-to-end integration tests for sensor simulation REST API, SignalR floor capacity sync,
/// Booking/Session consistency guards, and cross-role <see cref="LotAccess"/> permissions.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public sealed class SensorApiConsistencyIntegrationTests : ParkingApiTestBase
{
    public SensorApiConsistencyIntegrationTests(ParkingApiFactory factory) : base(factory) { }

    private sealed record SimulationResultData(
        bool PublishedToBroker,
        bool Applied,
        bool Guarded,
        string Reason,
        string Topic);

    private sealed record BatchSimulationResultData(
        string LotCode,
        int RequestedCount,
        int SimulatedCount,
        List<SimulationResultData> Results);

    private sealed record StatusResultData(
        bool Enabled,
        bool IsConnected,
        string BrokerHost,
        int BrokerPort,
        bool AutoSimulationEnabled,
        string? AutoSimulationLotCode);

    private async Task<(ParkingLotData Lot, FloorData Floor, List<SlotData> Slots)> CreateLotWithSlotsAsync(
        TestUser owner,
        int count = 4)
    {
        var lot = await CreateOkAsync(owner);
        var floor = (await PostAsync<FloorData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, owner)).Data!;
        var zone = (await PostAsync<ZoneData>($"{ManagerBase}/{lot.Id}/floors/{floor.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, owner)).Data!;
        var bulk = (await PostAsync<BulkData>($"{ManagerBase}/{lot.Id}/zones/{zone.Id}/slots/bulk", new { count }, owner)).Data!;
        return (lot, floor, bulk.Slots);
    }

    private TestUser CreateAssignedStaff(out string _)
    {
        var staff = NewUser("Staff");
        _ = staff.UserId.ToString();
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        return staff;
    }

    [Fact]
    public async Task SimulateSingleSlot_AvailableToOccupiedToAvailable_ShouldPersistHistoryAndBroadcastCapacity()
    {
        var owner = NewManager();
        var admin = NewAdmin();
        var (lot, floor, slots) = await CreateLotWithSlotsAsync(owner, count: 2);
        var slot = slots[0];

        var occupyResp = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = slot.SlotCode, occupied = true, distanceCm = 35.0, batteryPercent = 96 },
            admin);

        occupyResp.Status.Should().Be(HttpStatusCode.OK, occupyResp.Body);
        occupyResp.Data!.Applied.Should().BeTrue();
        occupyResp.Data.Reason.Should().Be("APPLIED");
        occupyResp.Data.Topic.Should().Be($"smartparking/lots/{lot.Code.ToLowerInvariant()}/slots/{slot.SlotCode}/sensor");

        var dbSlotAfterIn = await Factory.WithDbAsync(db =>
            db.ParkingSlots.Include(s => s.StatusHistories).SingleAsync(s => s.Id == slot.Id));
        dbSlotAfterIn.Status.Should().Be(SlotStatus.Occupied);
        dbSlotAfterIn.CurrentPlateNumber.Should().BeNull();
        dbSlotAfterIn.StatusHistories.Should().Contain(h => h.TriggeredBy == "System/Sensor" && h.NewStatus == SlotStatus.Occupied);

        Factory.Notifier.SlotChanges.Should().Contain(s => s.Id == slot.Id && s.Status == SlotStatus.Occupied && s.CurrentPlateNumber == null);
        Factory.Notifier.FloorCapacityChanges.Should().Contain(c => c.FloorId == floor.Id && c.AvailableCount == 1 && c.TotalCount == 2);

        // Repeat same telemetry -> idempotent no-op
        var repeatResp = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = slot.SlotCode, occupied = true },
            admin);
        repeatResp.Status.Should().Be(HttpStatusCode.OK);
        repeatResp.Data!.Applied.Should().BeFalse();
        repeatResp.Data.Reason.Should().Be("IDEMPOTENT_NO_OP");

        // Car exits sensor-occupied slot (CurrentPlateNumber == null) -> Available
        var exitResp = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = slot.SlotCode, occupied = false },
            admin);
        exitResp.Status.Should().Be(HttpStatusCode.OK);
        exitResp.Data!.Applied.Should().BeTrue();

        var dbSlotAfterOut = await Factory.WithDbAsync(db => db.ParkingSlots.SingleAsync(s => s.Id == slot.Id));
        dbSlotAfterOut.Status.Should().Be(SlotStatus.Available);
    }

    [Fact]
    public async Task ConsistencyGuards_ShouldProtectBookingReservation_ActiveSessionPlate_AndSafetySwitch()
    {
        var owner = NewManager();
        var admin = NewAdmin();
        var (lot, _, slots) = await CreateLotWithSlotsAsync(owner, count: 4);
        var reservedSlot = slots[0];
        var sessionSlot = slots[1];
        var safetySlot = slots[2];
        var freeSlot = slots[3];

        // 1. Booking reservation via HoldSlotCommand
        var bookingOwner = Guid.NewGuid();
        using (var scope = Factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var hold = await sender.Send(new HoldSlotCommand(reservedSlot.Id, bookingOwner, "51H-555.55", DateTime.UtcNow.AddHours(1)));
            hold.Success.Should().BeTrue();
        }

        // 2. Active Session check-in with plate number via REST API / PATCH
        var occupySession = await PatchAsync<object>(
            $"/api/v1/slots/{sessionSlot.SlotCode}/status?lotId={lot.Id}",
            new { status = (int)SlotStatus.Occupied, plateNumber = "51K-999.99", reason = "Check-in session" },
            admin);
        occupySession.Status.Should().Be(HttpStatusCode.OK, occupySession.Body);

        // 3. Arm Safety Switch: occupy sensor slot cleanly first, then request Maintenance
        (await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = safetySlot.SlotCode, occupied = true },
            admin)).Status.Should().Be(HttpStatusCode.OK);
        (await PatchAsync<object>(
            $"/api/v1/slots/{safetySlot.SlotCode}/status?lotId={lot.Id}",
            new { status = (int)SlotStatus.Maintenance, reason = "Bảo trì định kỳ" },
            admin)).Status.Should().Be(HttpStatusCode.OK);

        // Verify Booking Reserved slot is protected against both occupied=true and occupied=false
        var resOcc = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = reservedSlot.SlotCode, occupied = true },
            admin);
        resOcc.Data!.Guarded.Should().BeTrue();
        resOcc.Data.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_RESERVATION");

        var resFree = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = reservedSlot.SlotCode, occupied = false },
            admin);
        resFree.Data!.Guarded.Should().BeTrue();
        resFree.Data.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_RESERVATION");

        // Verify Active Session Occupied slot (with plate) is protected against sensor exit
        var sessFree = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = sessionSlot.SlotCode, occupied = false },
            admin);
        sessFree.Data!.Guarded.Should().BeTrue();
        sessFree.Data.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_SESSION");

        // Verify Batch Simulation skips Reserved, Active Session, and Maintenance-armed slots?
        // Note: safetySlot has Status=Occupied & CurrentPlateNumber=null & PendingStatus=Maintenance,
        // and freeSlot has Status=Available. Asking batch to set occupied=true affects ONLY freeSlot!
        var batchResp = await PostAsync<BatchSimulationResultData>(
            "/api/v1/sensors/simulate-batch",
            new { lotCode = lot.Code, count = 10, occupied = true },
            admin);
        batchResp.Status.Should().Be(HttpStatusCode.OK, batchResp.Body);
        batchResp.Data!.SimulatedCount.Should().Be(1);

        // Verify Safety Switch triggers when sensor signals exit on safetySlot
        var safetyExit = await PostAsync<SimulationResultData>(
            "/api/v1/sensors/simulate",
            new { lotCode = lot.Code, slotCode = safetySlot.SlotCode, occupied = false },
            admin);
        safetyExit.Data!.Applied.Should().BeTrue();

        var (r, sess, saf, fr) = await Factory.WithDbAsync(async db =>
        {
            var resSlot = await db.ParkingSlots.SingleAsync(s => s.Id == reservedSlot.Id);
            var sessSlot = await db.ParkingSlots.SingleAsync(s => s.Id == sessionSlot.Id);
            var safSlot = await db.ParkingSlots.SingleAsync(s => s.Id == safetySlot.Id);
            var freeDbSlot = await db.ParkingSlots.SingleAsync(s => s.Id == freeSlot.Id);
            return (resSlot, sessSlot, safSlot, freeDbSlot);
        });

        r.Status.Should().Be(SlotStatus.Reserved);
        r.ReservedByUserId.Should().Be(bookingOwner);

        sess.Status.Should().Be(SlotStatus.Occupied);
        sess.CurrentPlateNumber.Should().Be("51K-999.99");

        saf.Status.Should().Be(SlotStatus.Maintenance);

        fr.Status.Should().Be(SlotStatus.Occupied);
    }

    [Fact]
    public async Task CrossRoleAuthorization_ShouldEnforceLotAccessForAdminManagerStaffAndCustomer()
    {
        var manager1 = NewManager();
        var manager2 = NewManager();
        var staffOnDuty = CreateAssignedStaff(out _);
        var staffOffDuty = CreateAssignedStaff(out _);
        var customer = NewUser("Customer");
        var admin = NewAdmin();

        var (lot1, _, slots1) = await CreateLotWithSlotsAsync(manager1, count: 2);
        var (lot2, _, slots2) = await CreateLotWithSlotsAsync(manager2, count: 2);

        // Put staffOnDuty actively on duty at lot1
        var assignResp = await PostAsync<object>($"{ManagerBase}/{lot1.Id}/staff", new { staffUserId = staffOnDuty.UserId }, manager1);
        assignResp.Status.Should().Be(HttpStatusCode.Created, assignResp.Body);

        // Customer blocked from all sensor endpoints
        (await GetAsync<object>($"/api/v1/sensors/status?lotIdOrCode={lot1.Code}", customer)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>("/api/v1/sensors/simulate", new { lotCode = lot1.Code, slotCode = slots1[0].SlotCode, occupied = true }, customer))
            .Status.Should().Be(HttpStatusCode.Forbidden);

        // Staff on duty: allowed on lot1, forbidden on lot2, forbidden on auto-simulate
        (await PostAsync<SimulationResultData>("/api/v1/sensors/simulate", new { lotCode = lot1.Code, slotCode = slots1[0].SlotCode, occupied = true }, staffOnDuty))
            .Status.Should().Be(HttpStatusCode.OK);
        (await PostAsync<object>("/api/v1/sensors/simulate", new { lotCode = lot2.Code, slotCode = slots2[0].SlotCode, occupied = true }, staffOnDuty))
            .Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>("/api/v1/sensors/auto-simulate", new { enabled = true, lotCode = lot1.Code }, staffOnDuty))
            .Status.Should().Be(HttpStatusCode.Forbidden);

        // Off-duty staff: forbidden everywhere
        (await GetAsync<object>($"/api/v1/sensors/status?lotIdOrCode={lot1.Code}", staffOffDuty)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>("/api/v1/sensors/simulate", new { lotCode = lot1.Code, slotCode = slots1[0].SlotCode, occupied = false }, staffOffDuty))
            .Status.Should().Be(HttpStatusCode.Forbidden);

        // Manager1: allowed on lot1 (including auto-simulate scoped to lot1), forbidden on lot2 or system-wide auto-simulate
        (await PostAsync<StatusResultData>("/api/v1/sensors/auto-simulate", new { enabled = true, intervalSeconds = 8, lotCode = lot1.Code }, manager1))
            .Status.Should().Be(HttpStatusCode.OK);
        (await PostAsync<object>("/api/v1/sensors/auto-simulate", new { enabled = true, lotCode = lot2.Code }, manager1))
            .Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>("/api/v1/sensors/auto-simulate", new { enabled = false }, manager1))
            .Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync<object>("/api/v1/sensors/simulate", new { lotCode = lot2.Code, slotCode = slots2[0].SlotCode, occupied = true }, manager1))
            .Status.Should().Be(HttpStatusCode.Forbidden);

        // Admin: allowed globally (turn off auto-simulation cleanly)
        var adminAuto = await PostAsync<StatusResultData>("/api/v1/sensors/auto-simulate", new { enabled = false }, admin);
        adminAuto.Status.Should().Be(HttpStatusCode.OK, adminAuto.Body);
        adminAuto.Data!.AutoSimulationEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task SubscriberWorkerAndAutoSimulationTick_ShouldProcessMqttPayloadAndIncrementCounters()
    {
        var manager = NewManager();
        var (lot, _, slots) = await CreateLotWithSlotsAsync(manager, count: 1);
        var slot = slots[0];

        var subscriber = Factory.Services.GetRequiredService<IMqttSensorSubscriber>();
        var publisher = Factory.Services.GetRequiredService<IMqttSensorPublisher>();
        var scopeFactory = Factory.Services.GetRequiredService<IServiceScopeFactory>();
        var logger = Factory.Services.GetRequiredService<ILogger<MqttSensorSubscriberWorker>>();
        var beforeCount = publisher.GetStatus().MessagesProcessed;

        using var worker = new MqttSensorSubscriberWorker(subscriber, publisher, scopeFactory, logger);
        await worker.ProcessIncomingMessageAsync(
            $"smartparking/lots/{lot.Code}/slots/{slot.SlotCode}/sensor",
            "{\"occupied\":true,\"distanceCm\":33.5}",
            CancellationToken.None);

        publisher.GetStatus().MessagesProcessed.Should().Be(beforeCount + 1);
        var dbStatusAfterMsg = await Factory.WithDbAsync(db =>
            db.ParkingSlots.Where(s => s.Id == slot.Id).Select(s => s.Status).SingleAsync());
        dbStatusAfterMsg.Should().Be(SlotStatus.Occupied);

        using var scope = Factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var tickResult = await sender.Send(new RunAutoSimulationTickCommand(lot.Code));
        tickResult.Should().BeTrue();
    }
}
