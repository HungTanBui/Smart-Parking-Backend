using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Sensors;

/// <summary>
/// Sensor status responses keep the broker address, last broker error and auto-simulation lot for Admin callers only.
/// </summary>
public class SensorStatusVisibilityTests
{
    [Fact]
    public async Task GetSensorSystemStatus_RedactsErrorAndAutoSimLot_ForStaffAndManager_KeepsForAdmin()
    {
        var lot = ParkingLot.Create("LOT-A", "Bãi A", "123 Lê Lợi");
        var managerId = Guid.NewGuid();
        lot.AssignManager(managerId, Guid.NewGuid());
        var staffId = Guid.NewGuid();

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([lot]);
        var assignRepo = new Mock<IStaffAssignmentRepository>();
        assignRepo.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([StaffAssignment.Create(staffId, lot.Id)]);

        var fullStatus = new MqttSensorStatusDto(
            Enabled: true,
            IsConnected: true,
            BrokerHost: "emqx.internal",
            BrokerPort: 1883,
            TopicFilter: "parking/#",
            AutoSimulationEnabled: true,
            AutoSimulationIntervalSeconds: 10,
            AutoSimulationLotCode: "LOT-OTHER",
            MessagesProcessed: 15,
            LastMessageAtUtc: null,
            LastError: "Socket timeout",
            IsSubscribed: true);

        var publisher = new Mock<IMqttSensorPublisher>();
        publisher.Setup(p => p.GetStatus()).Returns(fullStatus);

        var handler = new GetSensorSystemStatusHandler(
            publisher.Object,
            lotRepo.Object,
            assignRepo.Object,
            new LotAccess(lotRepo.Object, assignRepo.Object));

        var adminResult = await handler.Handle(
            new GetSensorSystemStatusQuery(new LotCaller(Guid.NewGuid(), IsAdmin: true, IsManager: false, IsStaff: false)),
            CancellationToken.None);
        adminResult.BrokerHost.Should().Be("emqx.internal");
        adminResult.BrokerPort.Should().Be(1883);
        adminResult.LastError.Should().Be("Socket timeout");
        adminResult.AutoSimulationLotCode.Should().Be("LOT-OTHER");
        adminResult.Enabled.Should().BeTrue();
        adminResult.IsConnected.Should().BeTrue();
        adminResult.IsSubscribed.Should().BeTrue();

        var managerResult = await handler.Handle(
            new GetSensorSystemStatusQuery(new LotCaller(managerId, IsAdmin: false, IsManager: true, IsStaff: false)),
            CancellationToken.None);
        managerResult.BrokerHost.Should().Be("emqx.internal");
        managerResult.BrokerPort.Should().Be(1883);
        managerResult.LastError.Should().BeNull();
        managerResult.AutoSimulationLotCode.Should().BeNull();
        managerResult.Enabled.Should().BeTrue();
        managerResult.IsConnected.Should().BeTrue();
        managerResult.IsSubscribed.Should().BeTrue();

        var staffResult = await handler.Handle(
            new GetSensorSystemStatusQuery(new LotCaller(staffId, IsAdmin: false, IsManager: false, IsStaff: true)),
            CancellationToken.None);
        staffResult.BrokerHost.Should().Be("emqx.internal");
        staffResult.BrokerPort.Should().Be(1883);
        staffResult.LastError.Should().BeNull();
        staffResult.AutoSimulationLotCode.Should().BeNull();
        staffResult.Enabled.Should().BeTrue();
        staffResult.IsConnected.Should().BeTrue();
        staffResult.IsSubscribed.Should().BeTrue();
    }
    [Fact]
    public async Task ConfigureSensorAutoSimulation_RedactsErrorAndAutoSimLot_ForManager_KeepsForAdmin()
    {
        var lot = ParkingLot.Create("LOT-A", "Bãi A", "123 Lê Lợi");
        var managerId = Guid.NewGuid();
        lot.AssignManager(managerId, Guid.NewGuid());

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        lotRepo.Setup(r => r.IsManagedByAsync(lot.Id, managerId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var assignRepo = new Mock<IStaffAssignmentRepository>();

        var configuredStatus = new MqttSensorStatusDto(
            Enabled: true,
            IsConnected: false,
            BrokerHost: "emqx.internal",
            BrokerPort: 1883,
            TopicFilter: "parking/#",
            AutoSimulationEnabled: true,
            AutoSimulationIntervalSeconds: 8,
            AutoSimulationLotCode: lot.Code,
            MessagesProcessed: 3,
            LastMessageAtUtc: null,
            LastError: "Broker offline",
            IsSubscribed: false);

        var publisher = new Mock<IMqttSensorPublisher>();
        publisher.Setup(p => p.ConfigureAutoSimulation(true, 8, lot.Code)).Returns(configuredStatus);

        var handler = new ConfigureSensorAutoSimulationHandler(
            lotRepo.Object,
            new LotAccess(lotRepo.Object, assignRepo.Object),
            publisher.Object);

        var managerResult = await handler.Handle(
            new ConfigureSensorAutoSimulationCommand(
                true, 8, lot.Code, null,
                new LotCaller(managerId, IsAdmin: false, IsManager: true, IsStaff: false)),
            CancellationToken.None);
        managerResult.BrokerHost.Should().Be("emqx.internal");
        managerResult.BrokerPort.Should().Be(1883);
        managerResult.LastError.Should().BeNull();
        managerResult.AutoSimulationLotCode.Should().BeNull();
        managerResult.Enabled.Should().BeTrue();
        managerResult.IsConnected.Should().BeFalse();
        managerResult.IsSubscribed.Should().BeFalse();
        managerResult.AutoSimulationEnabled.Should().BeTrue();

        var adminResult = await handler.Handle(
            new ConfigureSensorAutoSimulationCommand(
                true, 8, lot.Code, null,
                new LotCaller(Guid.NewGuid(), IsAdmin: true, IsManager: false, IsStaff: false)),
            CancellationToken.None);
        adminResult.BrokerHost.Should().Be("emqx.internal");
        adminResult.BrokerPort.Should().Be(1883);
        adminResult.LastError.Should().Be("Broker offline");
        adminResult.AutoSimulationLotCode.Should().Be(lot.Code);
    }

    [Fact]
    public void ForCaller_NonAdmin_OmitsInternalFieldsFromJson()
    {
        var status = new MqttSensorStatusDto(true, true, "emqx.internal", 1883, "parking/#", false, 5, "LOT-A", 1, null, "boom");

        var json = System.Text.Json.JsonSerializer.Serialize(status.ForCaller(isAdmin: false),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        json.Should().NotContain("lastError").And.NotContain("autoSimulationLotCode");
        json.Should().Contain("\"brokerHost\":\"emqx.internal\"").And.Contain("\"brokerPort\":1883");
        json.Should().Contain("\"isConnected\":true");
    }
}
