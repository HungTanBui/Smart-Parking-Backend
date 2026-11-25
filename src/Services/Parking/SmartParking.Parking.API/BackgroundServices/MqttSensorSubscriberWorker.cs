using MediatR;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.API.BackgroundServices;

/// <summary>
/// Maintains the EMQX MQTT subscription connection and dispatches incoming IoT sensor telemetry messages
/// through <see cref="ProcessSensorTelemetryCommand"/> with automatic reconnection.
/// </summary>
public sealed class MqttSensorSubscriberWorker : BackgroundService
{
    private readonly IMqttSensorSubscriber _subscriber;
    private readonly IMqttSensorPublisher _publisher;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MqttSensorSubscriberWorker> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="MqttSensorSubscriberWorker"/>.
    /// </summary>
    /// <param name="subscriber">MQTT broker subscription manager.</param>
    /// <param name="publisher">MQTT runtime status and counter service.</param>
    /// <param name="scopeFactory">Service scope factory for resolving scoped MediatR handlers.</param>
    /// <param name="logger">Logger instance.</param>
    public MqttSensorSubscriberWorker(
        IMqttSensorSubscriber subscriber,
        IMqttSensorPublisher publisher,
        IServiceScopeFactory scopeFactory,
        ILogger<MqttSensorSubscriberWorker> logger)
    {
        _subscriber = subscriber;
        _publisher = publisher;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Parses a raw MQTT topic and JSON payload into a normalized <see cref="SensorTelemetryPayload"/>.
    /// Supports "Có xe"/"Trống", "Occupied"/"Available", boolean, integer, and distance inference.
    /// </summary>
    /// <param name="topic">MQTT topic on which the message arrived.</param>
    /// <param name="payloadJson">Raw JSON payload string.</param>
    /// <param name="occupancyDistanceThresholdCm">Distance threshold (cm) below which a reading counts as occupied.</param>
    /// <returns>A parsed payload if valid; otherwise null.</returns>
    public static SensorTelemetryPayload? ParseTelemetryMessage(
        string topic,
        string payloadJson,
        double occupancyDistanceThresholdCm = SensorTelemetryParser.DefaultOccupancyDistanceThresholdCm) =>
        SensorTelemetryParser.TryParse(topic, payloadJson, occupancyDistanceThresholdCm, out var parsed, out _)
            ? parsed
            : null;

    /// <summary>
    /// Handles a single incoming MQTT telemetry message within a fresh DI scope.
    /// </summary>
    /// <param name="topic">Incoming MQTT topic.</param>
    /// <param name="payloadJson">Raw JSON message body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task ProcessIncomingMessageAsync(string topic, string payloadJson, CancellationToken cancellationToken)
    {
        var threshold = _subscriber.GetOccupancyDistanceThresholdCm();
        if (!SensorTelemetryParser.TryParse(topic, payloadJson, threshold, out var payload, out var failureReason) || payload == null)
        {
            _logger.LogWarning("Rejected MQTT sensor payload on topic '{Topic}': {Reason}.", topic, failureReason);
            try
            {
                using var rejectedScope = _scopeFactory.CreateScope();
                TryRecordRejectedTelemetry(rejectedScope.ServiceProvider, topic, failureReason);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Could not record rejected telemetry diagnostic for topic '{Topic}'.", topic);
            }

            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            _publisher.RecordMessageReceived();
            await sender.Send(new ProcessSensorTelemetryCommand(payload, "MQTT", topic), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error processing sensor telemetry from topic '{Topic}'.", topic);
        }
    }

    /// <summary>
    /// Continuously verifies EMQX connectivity and active topic subscriptions, reconnecting when needed.
    /// </summary>
    /// <param name="stoppingToken">Host shutdown cancellation token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_publisher.GetStatus().Enabled)
        {
            _logger.LogInformation("MQTT sensor subscriber is disabled by configuration.");
            return;
        }

        var reconnectDelay = TimeSpan.FromSeconds(_subscriber.GetReconnectDelaySeconds());

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var status = _publisher.GetStatus();
                if (!status.IsConnected || !status.IsSubscribed || !_subscriber.IsSubscribed)
                {
                    await _subscriber.EnsureConnectedAndSubscribedAsync(ProcessIncomingMessageAsync, stoppingToken);
                }

                await Task.Delay(reconnectDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "MQTT sensor subscriber loop encountered an error; retrying in {DelaySeconds}s.", reconnectDelay.TotalSeconds);
                try
                {
                    await Task.Delay(reconnectDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private static void TryRecordRejectedTelemetry(IServiceProvider services, string topic, string failureReason)
    {
        var feed = services.GetService<ISensorTelemetryFeed>();
        if (feed == null)
        {
            return;
        }

        var now = services.GetService<TimeProvider>()?.GetUtcNow() ?? DateTimeOffset.UtcNow;
        SensorTopicHelper.TryParseTopic(topic, out var lotCode, out var slotCode, out var sensorId);
        feed.Record(new SensorTelemetryEventLogDto(
            Guid.NewGuid(),
            now,
            "MQTT",
            string.IsNullOrWhiteSpace(topic) ? "unknown" : topic.Trim(),
            string.IsNullOrWhiteSpace(sensorId) ? "unknown" : sensorId,
            string.IsNullOrWhiteSpace(lotCode) ? null : lotCode,
            null,
            slotCode,
            false,
            SensorTelemetryParser.UnknownLabel,
            null,
            null,
            false,
            false,
            failureReason));
    }
}
