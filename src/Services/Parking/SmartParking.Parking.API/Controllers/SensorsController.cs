using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.DTOs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Manages IoT parking slot sensor simulation and EMQX MQTT broker status queries with per-lot role authorization.
/// </summary>
[ApiController]
[Route("api/v1/sensors")]
[Authorize(Roles = "Staff,Admin,Manager")]
public sealed class SensorsController : ApiControllerBase
{
    /// <summary>
    /// Initializes a new instance of <see cref="SensorsController"/>.
    /// </summary>
    /// <param name="sender">MediatR request dispatcher.</param>
    public SensorsController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Returns the EMQX MQTT broker connection state and auto-simulation configuration.
    /// Non-admin callers must have active authority over the specified (or at least one) parking lot.
    /// </summary>
    /// <param name="lotIdOrCode">Optional lot identifier or code filter for per-lot authorization checks.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>MQTT broker status snapshot.</returns>
    [HttpGet("status")]
    [ProducesResponseType(typeof(ApiResponse<MqttSensorStatusDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatus(
        [FromQuery] string? lotIdOrCode = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new GetSensorSystemStatusQuery(GetLotCaller(), lotIdOrCode),
            cancellationToken);

        return Ok(ApiResponse<MqttSensorStatusDto>.Ok(result, ParkingStructureMessages.SensorStatusRetrievedSuccess));
    }

    /// <summary>
    /// Returns recent IoT sensor telemetry events received via MQTT or API, scoped to the caller's authorized lots.
    /// </summary>
    /// <param name="lotIdOrCode">Optional lot identifier or code filter.</param>
    /// <param name="limit">Maximum number of recent events (1–50, default 20).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Newest sensor telemetry diagnostic entries.</returns>
    [HttpGet("telemetry")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SensorTelemetryEventLogDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTelemetryFeed(
        [FromQuery] string? lotIdOrCode = null,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new GetSensorTelemetryEventsQuery(GetLotCaller(), lotIdOrCode, limit),
            cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<SensorTelemetryEventLogDto>>.Ok(
            result,
            ParkingStructureMessages.SensorTelemetryEventsRetrievedSuccess));
    }

    /// <summary>
    /// Ingests an IoT slot sensor telemetry reading ("Có xe" / "Trống", boolean, or ultrasonic distance) with per-lot role checks.
    /// </summary>
    /// <param name="request">Multi-format sensor telemetry payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Broker publish status and guarded slot transition result.</returns>
    [HttpPost("telemetry")]
    [ProducesResponseType(typeof(ApiResponse<SensorSimulationResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> IngestTelemetry(
        [FromBody] IngestSensorTelemetryRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new IngestSensorTelemetryCommand(
                request.LotCode,
                request.LotId,
                request.SlotCode,
                request.SensorId,
                request.Occupied,
                request.Status,
                request.DistanceCm,
                request.BatteryPercent,
                request.PublishToBroker,
                GetLotCaller()),
            cancellationToken);

        return Ok(ApiResponse<SensorSimulationResultDto>.Ok(
            result,
            ParkingStructureMessages.SensorTelemetryIngestedSuccess));
    }

    /// <summary>
    /// Simulates a single slot sensor reading via EMQX while preserving Booking reservations and active Session plates.
    /// </summary>
    /// <param name="request">Target slot and occupancy payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>MQTT publish status and guarded slot update outcome.</returns>
    [HttpPost("simulate")]
    [ProducesResponseType(typeof(ApiResponse<SensorSimulationResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Simulate(
        [FromBody] SimulateSensorRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SimulateSensorEventCommand(
                request.LotCode,
                request.LotId,
                request.SlotCode,
                request.Occupied,
                request.DistanceCm,
                request.BatteryPercent,
                request.PlateNumber,
                GetLotCaller()),
            cancellationToken);

        return Ok(ApiResponse<SensorSimulationResultDto>.Ok(result, ParkingStructureMessages.SensorSimulatedSuccess));
    }

    /// <summary>
    /// Batch-simulates multiple unguarded parking slots in a lot or floor to demonstrate real-time SignalR map updates.
    /// </summary>
    /// <param name="request">Batch simulation options.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Batch simulation outcomes.</returns>
    [HttpPost("simulate-batch")]
    [ProducesResponseType(typeof(ApiResponse<SensorBatchSimulationResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SimulateBatch(
        [FromBody] SimulateSensorBatchRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SimulateSensorBatchCommand(
                request.LotCode,
                request.LotId,
                request.FloorNumber,
                request.Count,
                request.Occupied,
                GetLotCaller()),
            cancellationToken);

        return Ok(ApiResponse<SensorBatchSimulationResultDto>.Ok(result, ParkingStructureMessages.SensorBatchSimulatedSuccess));
    }

    /// <summary>
    /// Enables or disables periodic background sensor simulation. Allowed for Admin or the owning lot Manager.
    /// </summary>
    /// <param name="request">Auto-simulation runtime settings.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated MQTT broker and auto-simulation status snapshot.</returns>
    [HttpPost("auto-simulate")]
    [Authorize(Roles = "Admin,Manager")]
    [ProducesResponseType(typeof(ApiResponse<MqttSensorStatusDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfigureAutoSimulation(
        [FromBody] ConfigureAutoSimulationRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new ConfigureSensorAutoSimulationCommand(
                request.Enabled,
                request.IntervalSeconds,
                request.LotCode,
                request.LotId,
                GetLotCaller()),
            cancellationToken);

        return Ok(ApiResponse<MqttSensorStatusDto>.Ok(result, ParkingStructureMessages.SensorAutoSimConfiguredSuccess));
    }
}
