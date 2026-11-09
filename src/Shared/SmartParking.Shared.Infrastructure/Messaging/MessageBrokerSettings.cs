namespace SmartParking.Shared.Infrastructure.Messaging;

/// <summary>
/// Message broker settings bound from the "MessageBroker" configuration section.
/// </summary>
public class MessageBrokerSettings
{
    public const string SectionName = "MessageBroker";

    /// <summary>"RabbitMQ" or "InMemory" (default, for local runs and tests without a broker).</summary>
    public string Provider { get; set; } = "InMemory";
    public string Host { get; set; } = "localhost";
    public ushort Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public int RetryLimit { get; set; } = 3;
    public int InitialIntervalSeconds { get; set; } = 2;
    public int IntervalIncrementSeconds { get; set; } = 2;
}
