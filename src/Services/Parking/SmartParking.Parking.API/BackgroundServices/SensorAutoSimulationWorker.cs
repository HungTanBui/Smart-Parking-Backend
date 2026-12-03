using MediatR;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.API.BackgroundServices;

/// <summary>
/// Periodically triggers simulated IoT sensor events for unguarded slots when auto-simulation is enabled.
/// Disabled by default (<c>MqttSettings:EnableAutoSimulation = false</c>).
/// </summary>
public sealed class SensorAutoSimulationWorker : BackgroundService
{
    private readonly IMqttSensorPublisher _publisher;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SensorAutoSimulationWorker> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SensorAutoSimulationWorker"/>.
    /// </summary>
    /// <param name="publisher">MQTT status and runtime configuration provider.</param>
    /// <param name="scopeFactory">Service scope factory.</param>
    /// <param name="logger">Logger instance.</param>
    public SensorAutoSimulationWorker(
        IMqttSensorPublisher publisher,
        IServiceScopeFactory scopeFactory,
        ILogger<SensorAutoSimulationWorker> logger)
    {
        _publisher = publisher;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Polls runtime auto-simulation configuration and emits one safe simulated sensor tick per configured interval when enabled.
    /// </summary>
    /// <param name="stoppingToken">Host stopping token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var status = _publisher.GetStatus();
            var delaySeconds = Math.Clamp(status.AutoSimulationIntervalSeconds <= 0 ? 10 : status.AutoSimulationIntervalSeconds, 2, 300);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);

                var currentStatus = _publisher.GetStatus();
                if (!currentStatus.AutoSimulationEnabled)
                {
                    continue;
                }

                using var scope = _scopeFactory.CreateScope();
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                await sender.Send(new RunAutoSimulationTickCommand(currentStatus.AutoSimulationLotCode), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Sensor auto-simulation tick failed.");
            }
        }
    }
}
