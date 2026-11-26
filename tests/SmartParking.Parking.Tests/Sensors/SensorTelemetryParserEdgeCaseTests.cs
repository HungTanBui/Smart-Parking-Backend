using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Sensors;

public class SensorTelemetryParserEdgeCaseTests
{
    private const string Topic = "smartparking/lots/lot/slots/a1/sensor";

    /// <summary>Checks malformed signals fail with precise machine-readable reasons.</summary>
    /// <param name="json">The raw payload.</param>
    /// <param name="error">The expected error.</param>
    [Theory]
    [InlineData("", "EMPTY_PAYLOAD")]
    [InlineData("{", "INVALID_JSON")]
    [InlineData("[]", "INVALID_PAYLOAD")]
    [InlineData("{}", "MISSING_SIGNAL")]
    [InlineData("{\"occupied\":null}", "INVALID_OCCUPIED_VALUE")]
    [InlineData("{\"occupied\":2}", "INVALID_OCCUPIED_VALUE")]
    [InlineData("{\"occupied\":\"bad\",\"distanceCm\":10}", "INVALID_OCCUPIED_VALUE")]
    [InlineData("{\"status\":true}", "INVALID_STATUS_VALUE")]
    [InlineData("{\"status\":9}", "INVALID_STATUS_VALUE")]
    [InlineData("{\"status\":3}", "UNSUPPORTED_SENSOR_STATUS")]
    [InlineData("{\"status\":4}", "UNSUPPORTED_SENSOR_STATUS")]
    [InlineData("{\"status\":\"maintenance\"}", "UNSUPPORTED_SENSOR_STATUS")]
    [InlineData("{\"distance\":-1}", "INVALID_DISTANCE_CM")]
    public void TryParse_InvalidPayload_ReturnsFailureWithoutPayload(string json, string error)
    {
        SensorTelemetryParser.TryParse(Topic, json, 100, out var payload, out var reason).Should().BeFalse();
        payload.Should().BeNull(); reason.Should().Be(error);
    }

    /// <summary>Checks numeric and string occupancy aliases and strict distance boundaries.</summary>
    /// <param name="json">The payload.</param>
    /// <param name="occupied">The expected occupied value.</param>
    [Theory]
    [InlineData("{\"isOccupied\":1}", true)]
    [InlineData("{\"occupied\":0}", false)]
    [InlineData("{\"occupied\":\"TRUE\"}", true)]
    [InlineData("{\"occupied\":\"Trống\"}", false)]
    [InlineData("{\"STATE\":0}", false)]
    [InlineData("{\"status\":1}", true)]
    [InlineData("{\"status\":2}", true)]
    [InlineData("{\"status\":\"CÓ XE\"}", true)]
    [InlineData("{\"distance_cm\":100}", false)]
    [InlineData("{\"distance\":99.9}", true)]
    public void TryParse_SupportedSignal_NormalizesOccupancy(string json, bool occupied)
    {
        SensorTelemetryParser.TryParse(Topic, json, -1, out var payload, out var reason).Should().BeTrue();
        reason.Should().BeEmpty(); payload!.Occupied.Should().Be(occupied);
        payload.SlotCode.Should().Be("A1"); payload.SensorId.Should().Be("SNS-A1");
    }

    /// <summary>Checks payload metadata overrides topic defaults and malformed optional data stays absent.</summary>
    [Fact]
    public void TryParse_ExplicitMetadata_NormalizesFieldsAndParsesTimestamp()
    {
        var lot = Guid.NewGuid();
        var json = $$"""{"occupied":false,"slotCode":" b2 ","sensorId":" sensor ","lotCode":" custom ","lotId":"{{lot}}","batteryPercent":75,"timestamp":"2026-11-01T07:00:00+07:00","plateNumber":"51A12345"}""";
        SensorTelemetryParser.TryParse(Topic, json, 100, out var payload, out _).Should().BeTrue();
        payload!.SensorId.Should().Be("sensor"); payload.SlotCode.Should().Be("B2");
        payload.LotId.Should().Be(lot); payload.LotCode.Should().Be("custom"); payload.BatteryPercent.Should().Be(75);
        payload.PlateNumber.Should().Be("51A12345"); payload.Timestamp.Should().Be(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));
        SensorTelemetryParser.TryParse(Topic, """{"occupied":true,"lotId":"bad","batteryPercent":"bad","timestamp":"bad"}""", 100, out var malformed, out _).Should().BeTrue();
        malformed!.LotId.Should().BeNull(); malformed.BatteryPercent.Should().BeNull(); malformed.Timestamp.Should().BeNull();
    }

    /// <summary>Checks REST distance validation rejects non-finite values.</summary>
    /// <param name="distance">The invalid distance.</param>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1)]
    public void TryResolveSignal_InvalidDistance_ReportsDistanceError(double distance)
    {
        SensorTelemetryParser.TryResolveSignal(null, null, distance, 0, out _, out var error).Should().BeFalse();
        error.Should().Be("INVALID_DISTANCE_CM");
    }

    /// <summary>Checks REST signal precedence and textual error classification.</summary>
    /// <param name="explicitOccupied">The explicit occupancy flag.</param>
    /// <param name="status">The textual status.</param>
    /// <param name="distance">The distance fallback.</param>
    /// <param name="success">Whether resolution succeeds.</param>
    /// <param name="occupied">The expected occupancy.</param>
    /// <param name="error">The expected error.</param>
    [Theory]
    [InlineData(true, "maintenance", -1d, true, true, "")]
    [InlineData(false, "busy", 1d, true, false, "")]
    [InlineData(null, "empty", 1d, true, false, "")]
    [InlineData(null, "busy", 200d, true, true, "")]
    [InlineData(null, "Đang", null, false, false, "INVALID_STATUS_VALUE")]
    [InlineData(null, "reserved", 20d, false, false, "UNSUPPORTED_SENSOR_STATUS")]
    [InlineData(null, null, 99d, true, true, "")]
    [InlineData(null, null, 100d, true, false, "")]
    [InlineData(null, null, null, false, false, "MISSING_SIGNAL")]
    public void TryResolveSignal_SignalPrecedence_UsesExplicitThenStatusThenDistance(bool? explicitOccupied, string? status, double? distance, bool success, bool occupied, string error)
    {
        SensorTelemetryParser.TryResolveSignal(explicitOccupied, status, distance, 0, out var result, out var failure).Should().Be(success);
        result.Should().Be(occupied); failure.Should().Be(error);
        if (success) SensorTelemetryParser.ToOccupancyLabel(result).Should().Be(occupied ? SensorTelemetryParser.OccupiedLabel : SensorTelemetryParser.AvailableLabel);
    }

    /// <summary>Checks telemetry history enforces both allowed lot sets and explicit filters.</summary>
    [Fact]
    public void GetRecent_LotAccessAndFilters_ReturnsOnlyVisibleEventsNewestFirst()
    {
        var lotA = Guid.NewGuid(); var lotB = Guid.NewGuid(); var feed = new InMemorySensorTelemetryFeed();
        var first = new SensorTelemetryEventLogDto(Guid.NewGuid(), DateTimeOffset.UtcNow, "API", "topic", "sensor", "LotA", lotA, "A1", false, "Trống", null, null, true, false, "ok");
        var second = first with { EventId = Guid.NewGuid(), LotId = lotB, LotCode = "LotB" };
        var third = first with { EventId = Guid.NewGuid(), LotId = null, LotCode = "LotC" };
        feed.Record(first); feed.Record(second); feed.Record(third);
        feed.GetRecent(new HashSet<Guid> { lotA }, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "lotc" }).Select(e => e.EventId).Should().Equal(third.EventId, first.EventId);
        feed.GetRecent(new HashSet<Guid>(), new HashSet<string>()).Should().BeEmpty();
        feed.GetRecent(filterLotId: lotA).Select(e => e.EventId).Should().Equal(first.EventId);
        feed.GetRecent(filterLotCode: " lotc ", limit: 0).Select(e => e.EventId).Should().Equal(third.EventId);
        feed.GetRecent(filterLotId: Guid.NewGuid()).Should().BeEmpty();
    }
}
