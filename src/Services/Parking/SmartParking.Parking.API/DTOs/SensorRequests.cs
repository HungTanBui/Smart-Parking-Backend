namespace SmartParking.Parking.API.DTOs;

/// <summary>
/// Request body for simulating a single slot sensor telemetry reading via EMQX.
/// </summary>
/// <param name="SlotCode">Slot code within the parking lot (for example, G-A01).</param>
/// <param name="Occupied">Simulated physical occupancy status (true = car detected, false = empty).</param>
/// <param name="LotCode">Optional parking lot code.</param>
/// <param name="LotId">Optional parking lot ID.</param>
/// <param name="DistanceCm">Optional simulated ultrasonic distance in centimeters.</param>
/// <param name="BatteryPercent">Optional simulated sensor battery percentage.</param>
/// <param name="PlateNumber">Optional plate number carried with occupancy.</param>
public sealed record SimulateSensorRequest(
    string SlotCode,
    bool Occupied,
    string? LotCode = null,
    Guid? LotId = null,
    double? DistanceCm = null,
    int? BatteryPercent = null,
    string? PlateNumber = null);

/// <summary>
/// Request body for batch-simulating multiple eligible slots in a lot or floor.
/// </summary>
/// <param name="LotCode">Optional parking lot code.</param>
/// <param name="LotId">Optional parking lot ID.</param>
/// <param name="FloorNumber">Optional floor number filter.</param>
/// <param name="Count">Maximum number of slots to simulate (1–50, default 5).</param>
/// <param name="Occupied">Optional target occupancy; null toggles available/occupied slots.</param>
public sealed record SimulateSensorBatchRequest(
    string? LotCode = null,
    Guid? LotId = null,
    int? FloorNumber = null,
    int Count = 5,
    bool? Occupied = null);

/// <summary>
/// Request body for enabling or disabling periodic runtime auto-simulation.
/// </summary>
/// <param name="Enabled">True to enable background simulation; false to disable.</param>
/// <param name="IntervalSeconds">Optional interval in seconds between ticks (2–300).</param>
/// <param name="LotCode">Optional parking lot code filter (required for Managers).</param>
/// <param name="LotId">Optional parking lot ID filter.</param>
public sealed record ConfigureAutoSimulationRequest(
    bool Enabled,
    int? IntervalSeconds = null,
    string? LotCode = null,
    Guid? LotId = null);

/// <summary>
/// Request body for ingesting a multi-format IoT telemetry signal ("Có xe" / "Trống", boolean, or ultrasonic distance).
/// </summary>
/// <param name="SlotCode">Target slot code inside the parking lot (for example, G-A01).</param>
/// <param name="LotCode">Optional parking lot code.</param>
/// <param name="LotId">Optional parking lot ID.</param>
/// <param name="SensorId">Optional physical sensor identifier.</param>
/// <param name="Occupied">Optional explicit occupancy boolean.</param>
/// <param name="Status">Optional semantic status ("Có xe", "Trống", "Occupied", "Available").</param>
/// <param name="DistanceCm">Optional ultrasonic distance measurement in centimeters.</param>
/// <param name="BatteryPercent">Optional battery percentage.</param>
/// <param name="PublishToBroker">True to publish to EMQX when connected in addition to guarded processing.</param>
public sealed record IngestSensorTelemetryRequest(
    string SlotCode,
    string? LotCode = null,
    Guid? LotId = null,
    string? SensorId = null,
    bool? Occupied = null,
    string? Status = null,
    double? DistanceCm = null,
    int? BatteryPercent = null,
    bool PublishToBroker = true);
