using System.Text.Json.Serialization;

namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Represents an IoT sensor telemetry message published to or received from the EMQX MQTT broker.
/// </summary>
/// <param name="SensorId">Logical sensor identifier (for example, SNS-G-A01).</param>
/// <param name="LotCode">Optional parking lot code.</param>
/// <param name="LotId">Optional parking lot identifier.</param>
/// <param name="SlotCode">Target slot code inside the lot.</param>
/// <param name="Occupied">True when the sensor detects a vehicle in the slot; false when clear.</param>
/// <param name="DistanceCm">Optional ultrasonic distance measurement in centimeters.</param>
/// <param name="BatteryPercent">Optional battery percentage reported by the sensor.</param>
/// <param name="PlateNumber">Optional license plate reported alongside occupancy.</param>
/// <param name="Timestamp">Optional UTC timestamp of the reading.</param>
public sealed record SensorTelemetryPayload(
    string SensorId,
    string? LotCode,
    Guid? LotId,
    string SlotCode,
    bool Occupied,
    double? DistanceCm = null,
    int? BatteryPercent = null,
    string? PlateNumber = null,
    DateTimeOffset? Timestamp = null);

/// <summary>
/// Snapshot of MQTT broker connectivity and runtime sensor simulation state.
/// </summary>
/// <param name="Enabled">Whether MQTT integration is enabled in configuration.</param>
/// <param name="IsConnected">Whether the MQTT client currently has an active broker session.</param>
/// <param name="BrokerHost">Configured EMQX broker host name.</param>
/// <param name="BrokerPort">Configured EMQX broker TCP port.</param>
/// <param name="TopicFilter">Subscribed MQTT wildcard topic filter.</param>
/// <param name="AutoSimulationEnabled">Whether periodic background simulation is currently enabled.</param>
/// <param name="AutoSimulationIntervalSeconds">Simulation tick interval in seconds.</param>
/// <param name="AutoSimulationLotCode">Optional lot code scoping periodic simulation; Admin callers only, omitted otherwise.</param>
/// <param name="MessagesProcessed">Total telemetry messages processed by the subscriber since startup.</param>
/// <param name="LastMessageAtUtc">UTC timestamp of the last processed telemetry message.</param>
/// <param name="LastError">Last broker connection error message, if any; Admin callers only, omitted otherwise.</param>
/// <param name="IsSubscribed">Whether the subscriber has an active topic subscription with the broker.</param>
/// <param name="SubscribedTopicFilters">Active MQTT wildcard topic filters subscribed by the parking service.</param>
public sealed record MqttSensorStatusDto(
    bool Enabled,
    bool IsConnected,
    string BrokerHost,
    int BrokerPort,
    string TopicFilter,
    bool AutoSimulationEnabled,
    int AutoSimulationIntervalSeconds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AutoSimulationLotCode,
    long MessagesProcessed,
    DateTimeOffset? LastMessageAtUtc,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LastError,
    bool IsSubscribed = false,
    IReadOnlyList<string>? SubscribedTopicFilters = null)
{
    /// <summary>
    /// Returns the status as the caller may see it: the last broker error and the
    /// auto-simulation lot are kept for Admin callers and cleared for everyone else.
    /// </summary>
    /// <param name="isAdmin">Whether the caller is an Admin.</param>
    /// <returns>The full status for Admin callers, otherwise a copy without the internal fields.</returns>
    public MqttSensorStatusDto ForCaller(bool isAdmin) => isAdmin
        ? this
        : this with
        {
            LastError = null,
            AutoSimulationLotCode = null
        };
}

/// <summary>
/// Represents a single normalized telemetry event captured by the MQTT subscriber or telemetry ingestion API.
/// </summary>
/// <param name="EventId">Unique event identifier.</param>
/// <param name="ReceivedAtUtc">UTC timestamp when the event was processed.</param>
/// <param name="Source">Origin channel (<c>MQTT</c> or <c>API</c>).</param>
/// <param name="Topic">MQTT topic associated with the telemetry event.</param>
/// <param name="SensorId">Logical sensor identifier.</param>
/// <param name="LotCode">Resolved parking lot code, if known.</param>
/// <param name="LotId">Resolved parking lot ID, if known.</param>
/// <param name="SlotCode">Normalized slot code.</param>
/// <param name="Occupied">True when occupied ("Có xe"); false when available ("Trống").</param>
/// <param name="OccupancyLabel">Localized display status ("Có xe", "Trống", or "Không xác định").</param>
/// <param name="DistanceCm">Optional ultrasonic distance measurement in centimeters.</param>
/// <param name="BatteryPercent">Optional battery percentage.</param>
/// <param name="Applied">True when the slot database status changed.</param>
/// <param name="Guarded">True when a consistency guard preserved the slot state.</param>
/// <param name="Reason">Machine-readable processing outcome code.</param>
public sealed record SensorTelemetryEventLogDto(
    Guid EventId,
    DateTimeOffset ReceivedAtUtc,
    string Source,
    string Topic,
    string SensorId,
    string? LotCode,
    Guid? LotId,
    string SlotCode,
    bool Occupied,
    string OccupancyLabel,
    double? DistanceCm,
    int? BatteryPercent,
    bool Applied,
    bool Guarded,
    string Reason);

/// <summary>
/// Bounded thread-safe feed retaining the most recent IoT sensor telemetry events for operational diagnostics.
/// </summary>
public interface ISensorTelemetryFeed
{
    /// <summary>
    /// Appends a processed or rejected telemetry event into the ring buffer.
    /// </summary>
    /// <param name="entry">Telemetry event entry.</param>
    void Record(SensorTelemetryEventLogDto entry);

    /// <summary>
    /// Queries recent telemetry events filtered by caller scope and optional target lot.
    /// </summary>
    /// <param name="allowedLotIds">Optional allowed lot IDs (null for unbounded Admin access).</param>
    /// <param name="allowedLotCodes">Optional allowed lot codes (null for unbounded Admin access).</param>
    /// <param name="filterLotId">Optional explicit lot ID filter.</param>
    /// <param name="filterLotCode">Optional explicit lot code filter.</param>
    /// <param name="limit">Maximum items to return (clamped to 1..50).</param>
    /// <returns>Newest telemetry entries matching the filter.</returns>
    IReadOnlyList<SensorTelemetryEventLogDto> GetRecent(
        IReadOnlySet<Guid>? allowedLotIds = null,
        IReadOnlySet<string>? allowedLotCodes = null,
        Guid? filterLotId = null,
        string? filterLotCode = null,
        int limit = 20);
}

/// <summary>
/// Publishes simulated sensor telemetry messages to EMQX and exposes broker status controls.
/// </summary>
public interface IMqttSensorPublisher
{
    /// <summary>
    /// Publishes a single sensor telemetry payload to the configured MQTT broker.
    /// </summary>
    /// <param name="payload">The sensor telemetry payload to publish.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when published to the broker; false when the broker is unavailable or disabled.</returns>
    Task<bool> PublishSensorTelemetryAsync(SensorTelemetryPayload payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the current MQTT connectivity and auto-simulation state snapshot.
    /// </summary>
    /// <returns>A snapshot DTO of the current MQTT runtime state.</returns>
    MqttSensorStatusDto GetStatus();

    /// <summary>
    /// Updates runtime auto-simulation settings and returns the refreshed status snapshot.
    /// </summary>
    /// <param name="enabled">Whether periodic simulation should be active.</param>
    /// <param name="intervalSeconds">Optional interval override in seconds.</param>
    /// <param name="lotCode">Optional parking lot code filter.</param>
    /// <returns>The updated MQTT status snapshot.</returns>
    MqttSensorStatusDto ConfigureAutoSimulation(bool enabled, int? intervalSeconds = null, string? lotCode = null);

    /// <summary>
    /// Records that a telemetry message was received and processed by the subscriber worker.
    /// </summary>
    void RecordMessageReceived();
}

/// <summary>
/// Manages MQTT broker subscription lifecycle for the background sensor consumer worker.
/// </summary>
public interface IMqttSensorSubscriber
{
    /// <summary>
    /// Registers a message handler callback, connects to EMQX when needed, and subscribes to the sensor topic filter.
    /// </summary>
    /// <param name="onMessageReceivedAsync">Callback invoked with (topic, payloadJson, cancellationToken).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if connected and subscribed; false when MQTT is disabled or connection failed.</returns>
    Task<bool> EnsureConnectedAndSubscribedAsync(
        Func<string, string, CancellationToken, Task> onMessageReceivedAsync,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the configured delay in seconds before attempting to reconnect after a failure.
    /// </summary>
    /// <returns>Reconnect delay in seconds.</returns>
    int GetReconnectDelaySeconds();

    /// <summary>
    /// Indicates whether the MQTT client currently holds an active topic subscription.
    /// </summary>
    bool IsSubscribed => false;

    /// <summary>
    /// Returns the configured ultrasonic distance threshold in centimeters below which a slot is inferred occupied.
    /// </summary>
    /// <returns>Distance threshold in centimeters.</returns>
    double GetOccupancyDistanceThresholdCm() => 100.0;
}

/// <summary>
/// Shared helper for formatting and parsing MQTT sensor telemetry topics.
/// </summary>
public static class SensorTopicHelper
{
    /// <summary>
    /// Builds the standardized MQTT topic path for a lot code and slot code.
    /// </summary>
    /// <param name="lotCode">Parking lot code.</param>
    /// <param name="slotCode">Parking slot code.</param>
    /// <returns>Formatted MQTT topic (<c>smartparking/lots/{lotCode}/slots/{slotCode}/sensor</c>).</returns>
    public static string BuildTopic(string? lotCode, string slotCode)
    {
        var normalizedLot = string.IsNullOrWhiteSpace(lotCode) ? "default" : lotCode.Trim().ToLowerInvariant();
        var normalizedSlot = slotCode.Trim().ToUpperInvariant();
        return $"smartparking/lots/{normalizedLot}/slots/{normalizedSlot}/sensor";
    }

    /// <summary>
    /// Extracts the lot code and slot code from supported MQTT sensor topics.
    /// </summary>
    /// <param name="topic">Incoming MQTT topic path.</param>
    /// <param name="lotCode">Extracted lot code when matched.</param>
    /// <param name="slotCode">Extracted slot code when matched.</param>
    /// <returns>True when the topic matches a supported sensor topic pattern.</returns>
    public static bool TryParseTopic(string? topic, out string lotCode, out string slotCode) =>
        TryParseTopic(topic, out lotCode, out slotCode, out _);

    /// <summary>
    /// Extracts the lot code, slot code, and sensor ID from supported MQTT sensor topics:
    /// <c>smartparking/lots/{lotCode}/slots/{slotCode}/sensor|status</c> or <c>smartparking/sensors/{sensorId}/status|sensor</c>.
    /// </summary>
    /// <param name="topic">Incoming MQTT topic path.</param>
    /// <param name="lotCode">Extracted lot code when present.</param>
    /// <param name="slotCode">Extracted or inferred slot code when present.</param>
    /// <param name="sensorId">Extracted or synthesized logical sensor ID.</param>
    /// <returns>True when the topic matches a supported pattern.</returns>
    public static bool TryParseTopic(string? topic, out string lotCode, out string slotCode, out string sensorId)
    {
        lotCode = string.Empty;
        slotCode = string.Empty;
        sensorId = string.Empty;
        if (string.IsNullOrWhiteSpace(topic))
        {
            return false;
        }

        var parts = topic.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 6 &&
            parts[0].Equals("smartparking", StringComparison.OrdinalIgnoreCase) &&
            parts[1].Equals("lots", StringComparison.OrdinalIgnoreCase) &&
            parts[3].Equals("slots", StringComparison.OrdinalIgnoreCase) &&
            (parts[5].Equals("sensor", StringComparison.OrdinalIgnoreCase) ||
             parts[5].Equals("status", StringComparison.OrdinalIgnoreCase)))
        {
            lotCode = parts[2].Trim();
            slotCode = parts[4].Trim().ToUpperInvariant();
            sensorId = $"SNS-{slotCode}";
            return !string.IsNullOrWhiteSpace(lotCode) && !string.IsNullOrWhiteSpace(slotCode);
        }

        if (parts.Length == 4 &&
            parts[0].Equals("smartparking", StringComparison.OrdinalIgnoreCase) &&
            parts[1].Equals("sensors", StringComparison.OrdinalIgnoreCase) &&
            (parts[3].Equals("status", StringComparison.OrdinalIgnoreCase) ||
             parts[3].Equals("sensor", StringComparison.OrdinalIgnoreCase)))
        {
            sensorId = parts[2].Trim();
            if (string.IsNullOrWhiteSpace(sensorId))
            {
                return false;
            }

            if (sensorId.StartsWith("SNS-", StringComparison.OrdinalIgnoreCase) && sensorId.Length > 4)
            {
                slotCode = sensorId[4..].Trim().ToUpperInvariant();
            }

            return true;
        }

        return false;
    }
}
