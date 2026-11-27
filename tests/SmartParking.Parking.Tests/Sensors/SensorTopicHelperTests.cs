using FluentAssertions;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Sensors;

/// <summary>
/// Tests for <see cref="SensorTopicHelper"/>.
/// </summary>
public class SensorTopicHelperTests
{
    /// <summary>
    /// Verifies topic building and parsing, including empty and blank inputs.
    /// </summary>
    [Fact]
    public void SensorTopicHelper_BuildsAndParsesTopics()
    {
        SensorTopicHelper.BuildTopic(null, "a01").Should().Be("smartparking/lots/default/slots/A01/sensor");
        SensorTopicHelper.TryParseTopic("smartparking/lots/lot-1/slots/a01/sensor", out var lot, out var slot).Should().BeTrue();
        lot.Should().Be("lot-1");
        slot.Should().Be("A01");

        SensorTopicHelper.TryParseTopic(null, out _, out _, out _).Should().BeFalse();
        SensorTopicHelper.TryParseTopic("   ", out _, out _, out _).Should().BeFalse();
        SensorTopicHelper.TryParseTopic("smartparking/lots/ /slots/a01/sensor", out _, out _, out _).Should().BeFalse();
        SensorTopicHelper.TryParseTopic("smartparking/sensors/ /status", out _, out _, out _).Should().BeFalse();
    }
}
