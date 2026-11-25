namespace SmartParking.Payment.Infrastructure.Configuration;

/// <summary>
/// Strongly-typed configuration options for Message Broker per Microsoft Options Pattern.
/// </summary>
public class MessageBrokerSettings
{
    public const string SectionName = "MessageBroker";

    /// <summary>
    /// Messaging provider: "InMemory" (default for Local Dev/Test) or "RabbitMQ" (Production/Docker).
    /// </summary>
    public string Provider { get; set; } = "InMemory";

    /// <summary>
    /// RabbitMQ host server address.
    /// </summary>
    public string Host { get; set; } = "localhost";

    /// <summary>
    /// RabbitMQ port number (default 5672).
    /// </summary>
    public ushort Port { get; set; } = 5672;

    /// <summary>
    /// RabbitMQ virtual host.
    /// </summary>
    public string VirtualHost { get; set; } = "/";

    /// <summary>
    /// RabbitMQ username.
    /// </summary>
    public string Username { get; set; } = "guest";

    /// <summary>
    /// RabbitMQ password.
    /// </summary>
    public string Password { get; set; } = "guest";

    /// <summary>
    /// Number of auto-retry attempts for message consumer processing.
    /// </summary>
    public int RetryLimit { get; set; } = 3;

    /// <summary>
    /// Initial delay before first retry in seconds.
    /// </summary>
    public int InitialIntervalSeconds { get; set; } = 2;

    /// <summary>
    /// Delay increment added for each subsequent retry in seconds.
    /// </summary>
    public int IntervalIncrementSeconds { get; set; } = 2;
}

