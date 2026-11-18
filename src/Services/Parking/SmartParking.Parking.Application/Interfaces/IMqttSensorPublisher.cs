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
/// <param name="AutoSimulationLotCode">Optional lot code scoping periodic simulation.</param>
/// <param name="MessagesProcessed">Total telemetry messages processed by the subscriber since startup.</param>
/// <param name="LastMessageAtUtc">UTC timestamp of the last processed telemetry message.</param>
/// <param name="LastError">Last broker connection error message, if any.</param>
public sealed record MqttSensorStatusDto(
    bool Enabled,
    bool IsConnected,
    string BrokerHost,
    int BrokerPort,
    string TopicFilter,
    bool AutoSimulationEnabled,
    int AutoSimulationIntervalSeconds,
    string? AutoSimulationLotCode,
    long MessagesProcessed,
    DateTimeOffset? LastMessageAtUtc,
    string? LastError);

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
    /// Extracts the lot code and slot code from a standard sensor telemetry topic.
    /// </summary>
    /// <param name="topic">Incoming MQTT topic path.</param>
    /// <param name="lotCode">Extracted lot code when matched.</param>
    /// <param name="slotCode">Extracted slot code when matched.</param>
    /// <returns>True when the topic matches <c>smartparking/lots/{lotCode}/slots/{slotCode}/sensor</c>.</returns>
    public static bool TryParseTopic(string? topic, out string lotCode, out string slotCode)
    {
        lotCode = string.Empty;
        slotCode = string.Empty;
        if (string.IsNullOrWhiteSpace(topic))
        {
            return false;
        }

        var parts = topic.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 6 &&
            parts[0].Equals("smartparking", StringComparison.OrdinalIgnoreCase) &&
            parts[1].Equals("lots", StringComparison.OrdinalIgnoreCase) &&
            parts[3].Equals("slots", StringComparison.OrdinalIgnoreCase) &&
            parts[5].Equals("sensor", StringComparison.OrdinalIgnoreCase))
        {
            lotCode = parts[2];
            slotCode = parts[4].ToUpperInvariant();
            return true;
        }

        return false;
    }
}
