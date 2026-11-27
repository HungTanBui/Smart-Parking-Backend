using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Parking.Infrastructure.Messaging.Mqtt;

namespace SmartParking.Parking.Tests.Sensors;

/// <summary>
/// Tests for <see cref="MqttSensorService"/> local behavior.
/// </summary>
public class MqttSensorServiceTests
{
    /// <summary>
    /// Verifies static topic helpers, reconnect-delay clamping, distance-threshold fallback,
    /// a failed broker connect that fails fast with a recorded error, and idempotent disposal.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task MqttSensorService_HelpersThresholdsFailedConnectionAndDispose()
    {
        MqttSensorService.BuildTopic("LOT-1", "a01").Should().Be("smartparking/lots/lot-1/slots/A01/sensor");
        MqttSensorService.TryParseTopic("smartparking/lots/lot-1/slots/A01/sensor", out var parsedLot, out var parsedSlot).Should().BeTrue();
        parsedLot.Should().Be("lot-1");
        parsedSlot.Should().Be("A01");

        // Connect to a closed local port so the connection attempt fails immediately instead of timing out.
        var optionsZero = Options.Create(new MqttOptions
        {
            Enabled = true,
            Host = "127.0.0.1",
            Port = 1,
            ReconnectDelaySeconds = 0,
            AutoSimulationIntervalSeconds = 0,
            OccupancyDistanceThresholdCm = 0,
            ClientIdPrefix = new string('p', 50),
            Username = "user",
            Password = null,
            TopicFilter = "smartparking/lots/+/slots/+/sensor",
            AdditionalTopicFilters = [" ", "smartparking/lots/+/slots/+/sensor", "smartparking/sensors/+/status"]
        });

        using var service = new MqttSensorService(optionsZero, NullLogger<MqttSensorService>.Instance);
        service.GetReconnectDelaySeconds().Should().Be(5);
        service.GetOccupancyDistanceThresholdCm().Should().Be(100.0);

        var connected = await service.EnsureConnectedAndSubscribedAsync((_, _, _) => Task.CompletedTask);
        connected.Should().BeFalse();
        service.IsSubscribed.Should().BeFalse();

        var status = service.GetStatus();
        status.IsConnected.Should().BeFalse();
        status.LastError.Should().NotBeNullOrWhiteSpace();

        service.ConfigureAutoSimulation(false, intervalSeconds: 0, lotCode: "  ");
        service.Dispose();
        service.Dispose();

        var optionsPositive = Options.Create(new MqttOptions { ReconnectDelaySeconds = 10 });
        using var service2 = new MqttSensorService(optionsPositive, NullLogger<MqttSensorService>.Instance);
        service2.GetReconnectDelaySeconds().Should().Be(10);
    }
}
