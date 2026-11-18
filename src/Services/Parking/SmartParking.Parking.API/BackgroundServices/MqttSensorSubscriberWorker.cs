using System.Text.Json;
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
    /// Rejects malformed JSON or payloads missing an explicit boolean <c>occupied</c> field.
    /// </summary>
    /// <param name="topic">MQTT topic on which the message arrived.</param>
    /// <param name="payloadJson">Raw JSON payload string.</param>
    /// <returns>A parsed payload if valid; otherwise null.</returns>
    public static SensorTelemetryPayload? ParseTelemetryMessage(string topic, string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!TryGetPropertyIgnoreCase(doc.RootElement, "occupied", out var occupiedElement) ||
                occupiedElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            var occupied = occupiedElement.GetBoolean();
            SensorTopicHelper.TryParseTopic(topic, out var topicLotCode, out var topicSlotCode);

            var slotCode = TryGetStringIgnoreCase(doc.RootElement, "slotCode") ?? topicSlotCode;
            if (string.IsNullOrWhiteSpace(slotCode))
            {
                return null;
            }

            var lotCode = TryGetStringIgnoreCase(doc.RootElement, "lotCode") ?? (string.IsNullOrWhiteSpace(topicLotCode) ? null : topicLotCode);
            Guid? lotId = Guid.TryParse(TryGetStringIgnoreCase(doc.RootElement, "lotId"), out var parsedLotId) && parsedLotId != Guid.Empty
                ? parsedLotId
                : null;

            var sensorId = TryGetStringIgnoreCase(doc.RootElement, "sensorId") ?? $"SNS-{slotCode.Trim().ToUpperInvariant()}";
            double? distanceCm = TryGetPropertyIgnoreCase(doc.RootElement, "distanceCm", out var distEl) && distEl.ValueKind == JsonValueKind.Number && distEl.TryGetDouble(out var dist)
                ? dist
                : null;
            int? batteryPercent = TryGetPropertyIgnoreCase(doc.RootElement, "batteryPercent", out var batEl) && batEl.ValueKind == JsonValueKind.Number && batEl.TryGetInt32(out var bat)
                ? bat
                : null;
            var plateNumber = TryGetStringIgnoreCase(doc.RootElement, "plateNumber");
            DateTimeOffset? timestamp = DateTimeOffset.TryParse(TryGetStringIgnoreCase(doc.RootElement, "timestamp"), out var parsedTs)
                ? parsedTs
                : null;

            return new SensorTelemetryPayload(
                sensorId.Trim(),
                lotCode?.Trim(),
                lotId,
                slotCode.Trim().ToUpperInvariant(),
                occupied,
                distanceCm,
                batteryPercent,
                plateNumber,
                timestamp);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Handles a single incoming MQTT telemetry message within a fresh DI scope.
    /// </summary>
    /// <param name="topic">Incoming MQTT topic.</param>
    /// <param name="payloadJson">Raw JSON message body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task ProcessIncomingMessageAsync(string topic, string payloadJson, CancellationToken cancellationToken)
    {
        var payload = ParseTelemetryMessage(topic, payloadJson);
        if (payload == null)
        {
            _logger.LogWarning("Rejected malformed MQTT sensor payload on topic '{Topic}'.", topic);
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            _publisher.RecordMessageReceived();
            await sender.Send(new ProcessSensorTelemetryCommand(payload), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error processing sensor telemetry from topic '{Topic}'.", topic);
        }
    }

    /// <summary>
    /// Continuously verifies EMQX connectivity and reconnects with delay if disconnected.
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
                if (!_publisher.GetStatus().IsConnected)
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

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string propertyName, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? TryGetStringIgnoreCase(JsonElement obj, string propertyName) =>
        TryGetPropertyIgnoreCase(obj, propertyName, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;
}
