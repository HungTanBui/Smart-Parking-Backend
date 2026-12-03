using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Messaging.Mqtt;

/// <summary>
/// Thread-safe EMQX MQTT client wrapper supporting sensor telemetry publishing, topic subscription, and runtime simulation state.
/// </summary>
public sealed class MqttSensorService : IMqttSensorPublisher, IMqttSensorSubscriber, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly MqttOptions _options;
    private readonly ILogger<MqttSensorService> _logger;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly MqttFactory _factory = new();
    private IMqttClient? _client;

    private bool _autoSimulationEnabled;
    private int _autoSimulationIntervalSeconds;
    private string? _autoSimulationLotCode;
    private long _messagesProcessed;
    private DateTimeOffset? _lastMessageAtUtc;
    private string? _lastError;
    private Func<string, string, CancellationToken, Task>? _messageHandler;
    private bool _handlerAttached;
    private bool _subscribed;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="MqttSensorService"/>.
    /// </summary>
    /// <param name="options">Configured MQTT settings.</param>
    /// <param name="logger">Logger instance.</param>
    public MqttSensorService(IOptions<MqttOptions> options, ILogger<MqttSensorService> logger)
    {
        _options = options.Value;
        _logger = logger;
        _autoSimulationEnabled = _options.EnableAutoSimulation;
        _autoSimulationIntervalSeconds = Math.Clamp(_options.AutoSimulationIntervalSeconds <= 0 ? 10 : _options.AutoSimulationIntervalSeconds, 2, 300);
    }

    /// <summary>
    /// Builds the standardized MQTT topic path for a lot code and slot code.
    /// </summary>
    /// <param name="lotCode">Parking lot code.</param>
    /// <param name="slotCode">Parking slot code.</param>
    /// <returns>Standard MQTT topic path.</returns>
    public static string BuildTopic(string lotCode, string slotCode) =>
        SensorTopicHelper.BuildTopic(lotCode, slotCode);

    /// <summary>
    /// Attempts to extract <paramref name="lotCode"/> and <paramref name="slotCode"/> from a telemetry topic.
    /// </summary>
    /// <param name="topic">Incoming MQTT topic.</param>
    /// <param name="lotCode">Extracted lot code when matched.</param>
    /// <param name="slotCode">Extracted slot code when matched.</param>
    /// <returns>True when the topic matches <c>smartparking/lots/{lotCode}/slots/{slotCode}/sensor</c>.</returns>
    public static bool TryParseTopic(string? topic, out string lotCode, out string slotCode) =>
        SensorTopicHelper.TryParseTopic(topic, out lotCode, out slotCode);

    /// <inheritdoc />
    public async Task<bool> PublishSensorTelemetryAsync(SensorTelemetryPayload payload, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return false;
        }

        try
        {
            if (!await EnsureConnectedCoreAsync(subscribeToTopic: false, cancellationToken))
            {
                return false;
            }

            var topic = BuildTopic(payload.LotCode ?? "default", payload.SlotCode);
            var json = JsonSerializer.Serialize(payload, SerializerOptions);
            var message = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(Encoding.UTF8.GetBytes(json))
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();

            await _client!.PublishAsync(message, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _lastError = ex.Message;
            _logger.LogWarning(ex, "Failed to publish sensor telemetry for slot {SlotCode} to EMQX.", payload.SlotCode);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> EnsureConnectedAndSubscribedAsync(
        Func<string, string, CancellationToken, Task> onMessageReceivedAsync,
        CancellationToken cancellationToken = default)
    {
        _messageHandler = onMessageReceivedAsync;
        if (!_options.Enabled)
        {
            return false;
        }

        return await EnsureConnectedCoreAsync(subscribeToTopic: true, cancellationToken);
    }

    /// <inheritdoc />
    public int GetReconnectDelaySeconds() => Math.Clamp(_options.ReconnectDelaySeconds <= 0 ? 5 : _options.ReconnectDelaySeconds, 2, 60);

    /// <inheritdoc />
    public bool IsSubscribed => (_client?.IsConnected ?? false) && _subscribed;

    /// <inheritdoc />
    public double GetOccupancyDistanceThresholdCm() =>
        _options.OccupancyDistanceThresholdCm > 0 ? _options.OccupancyDistanceThresholdCm : 100.0;

    /// <inheritdoc />
    public MqttSensorStatusDto GetStatus() => new(
        _options.Enabled,
        _client?.IsConnected ?? false,
        _options.Host,
        _options.Port,
        _options.TopicFilter,
        _autoSimulationEnabled,
        _autoSimulationIntervalSeconds,
        _autoSimulationLotCode,
        Interlocked.Read(ref _messagesProcessed),
        _lastMessageAtUtc,
        _lastError,
        IsSubscribed,
        GetConfiguredTopicFilters());

    /// <inheritdoc />
    public MqttSensorStatusDto ConfigureAutoSimulation(bool enabled, int? intervalSeconds = null, string? lotCode = null)
    {
        _autoSimulationEnabled = enabled;
        if (intervalSeconds.HasValue && intervalSeconds.Value > 0)
        {
            _autoSimulationIntervalSeconds = Math.Clamp(intervalSeconds.Value, 2, 300);
        }

        _autoSimulationLotCode = string.IsNullOrWhiteSpace(lotCode) ? null : lotCode.Trim();
        return GetStatus();
    }

    /// <inheritdoc />
    public void RecordMessageReceived()
    {
        Interlocked.Increment(ref _messagesProcessed);
        _lastMessageAtUtc = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Releases the underlying MQTT client and synchronization lock.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _client?.Dispose();
        _connectLock.Dispose();
    }

    private async Task<bool> EnsureConnectedCoreAsync(bool subscribeToTopic, CancellationToken cancellationToken)
    {
        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            _client ??= _factory.CreateMqttClient();

            if (!_handlerAttached)
            {
                _client.ApplicationMessageReceivedAsync += HandleIncomingMessageAsync;
                _client.DisconnectedAsync += _ =>
                {
                    _subscribed = false;
                    return Task.CompletedTask;
                };
                _handlerAttached = true;
            }

            if (!_client.IsConnected)
            {
                _subscribed = false;
                var rawClientId = $"{_options.ClientIdPrefix}-{Environment.MachineName}-{Guid.NewGuid():N}";
                var clientId = rawClientId.Length > 48 ? rawClientId[..48] : rawClientId;
                var clientOptionsBuilder = new MqttClientOptionsBuilder()
                    .WithTcpServer(_options.Host, _options.Port)
                    .WithClientId(clientId)
                    .WithCleanSession();

                if (!string.IsNullOrWhiteSpace(_options.Username))
                {
                    clientOptionsBuilder.WithCredentials(_options.Username, _options.Password ?? string.Empty);
                }

                await _client.ConnectAsync(clientOptionsBuilder.Build(), cancellationToken);
                _lastError = null;
                _logger.LogInformation("Connected to EMQX MQTT broker at {Host}:{Port}.", _options.Host, _options.Port);
            }

            if (subscribeToTopic && _client.IsConnected && !_subscribed)
            {
                var filters = GetConfiguredTopicFilters();
                if (filters.Count > 0)
                {
                    var builder = _factory.CreateSubscribeOptionsBuilder();
                    foreach (var filter in filters)
                    {
                        builder = builder.WithTopicFilter(f => f.WithTopic(filter).WithAtLeastOnceQoS());
                    }

                    await _client.SubscribeAsync(builder.Build(), cancellationToken);
                }

                _subscribed = true;
            }

            return _client.IsConnected;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _lastError = ex.Message;
            _logger.LogWarning(ex, "Could not connect to EMQX MQTT broker at {Host}:{Port}.", _options.Host, _options.Port);
            return false;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private IReadOnlyList<string> GetConfiguredTopicFilters()
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(_options.TopicFilter))
        {
            var primary = _options.TopicFilter.Trim();
            if (seen.Add(primary))
            {
                list.Add(primary);
            }
        }

        if (_options.AdditionalTopicFilters != null)
        {
            foreach (var raw in _options.AdditionalTopicFilters)
            {
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    var trimmed = raw.Trim();
                    if (seen.Add(trimmed))
                    {
                        list.Add(trimmed);
                    }
                }
            }
        }

        return list;
    }

    private async Task HandleIncomingMessageAsync(MqttApplicationMessageReceivedEventArgs args)
    {
        var handler = _messageHandler;
        if (handler == null)
        {
            return;
        }

        var topic = args.ApplicationMessage.Topic ?? string.Empty;
        var payload = args.ApplicationMessage.ConvertPayloadToString() ?? string.Empty;
        await handler(topic, payload, CancellationToken.None);
    }
}
