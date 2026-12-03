namespace SmartParking.Parking.Infrastructure.Messaging.Mqtt;

/// <summary>
/// Strongly typed configuration options bound from <c>MqttSettings</c> for EMQX connectivity and sensor simulation.
/// </summary>
public sealed class MqttOptions
{
    /// <summary>Configuration section name in <c>appsettings.json</c> and environment overrides.</summary>
    public const string SectionName = "MqttSettings";

    /// <summary>Enables connecting to the EMQX MQTT broker.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>MQTT broker host name or container service name.</summary>
    public string Host { get; set; } = "localhost";

    /// <summary>MQTT TCP port (default 1883).</summary>
    public int Port { get; set; } = 1883;

    /// <summary>Optional MQTT username.</summary>
    public string? Username { get; set; }

    /// <summary>Optional MQTT password.</summary>
    public string? Password { get; set; }

    /// <summary>Client ID prefix used when creating the EMQX session.</summary>
    public string ClientIdPrefix { get; set; } = "smartparking-parking";

    /// <summary>Wildcard MQTT topic filter subscribed to by the parking service.</summary>
    public string TopicFilter { get; set; } = "smartparking/lots/+/slots/+/sensor";

    /// <summary>Additional wildcard MQTT topic filters subscribed alongside <see cref="TopicFilter"/>.</summary>
    public string[] AdditionalTopicFilters { get; set; } =
    [
        "smartparking/lots/+/slots/+/status",
        "smartparking/sensors/+/status",
        "smartparking/sensors/+/sensor"
    ];

    /// <summary>Ultrasonic distance threshold (cm) below which readings without explicit status count as occupied.</summary>
    public double OccupancyDistanceThresholdCm { get; set; } = 100.0;

    /// <summary>Delay in seconds between automatic reconnect attempts when EMQX is unavailable.</summary>
    public int ReconnectDelaySeconds { get; set; } = 5;

    /// <summary>When true, periodically simulates sensor readings across eligible slots.</summary>
    public bool EnableAutoSimulation { get; set; }

    /// <summary>Interval in seconds between automatic simulation ticks when enabled.</summary>
    public int AutoSimulationIntervalSeconds { get; set; } = 10;
}
