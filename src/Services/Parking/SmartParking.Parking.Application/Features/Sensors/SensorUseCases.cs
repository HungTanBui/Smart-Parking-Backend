using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Pricing;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Sensors;

/// <summary>
/// Result of evaluating and optionally applying an incoming IoT sensor telemetry message.
/// </summary>
/// <param name="Applied">True when the slot state actually changed and was persisted.</param>
/// <param name="Guarded">True when a consistency guard blocked the transition.</param>
/// <param name="Reason">Machine-readable outcome code.</param>
/// <param name="UpdatedSlot">Updated public slot DTO when applied; otherwise null.</param>
public sealed record SensorTelemetryProcessResult(
    bool Applied,
    bool Guarded,
    string Reason,
    ParkingSlotDto? UpdatedSlot);

/// <summary>
/// Result of simulating a single IoT sensor event through EMQX and the telemetry processor.
/// </summary>
/// <param name="PublishedToBroker">True when published to the EMQX MQTT broker.</param>
/// <param name="Applied">True when the slot state changed.</param>
/// <param name="Guarded">True when a cross-service guard preserved an active hold or session.</param>
/// <param name="Reason">Machine-readable processing outcome.</param>
/// <param name="Topic">MQTT topic used for the simulated reading.</param>
/// <param name="Payload">Normalized telemetry payload.</param>
/// <param name="Slot">Updated slot DTO when applied; otherwise null.</param>
public sealed record SensorSimulationResultDto(
    bool PublishedToBroker,
    bool Applied,
    bool Guarded,
    string Reason,
    string Topic,
    SensorTelemetryPayload Payload,
    ParkingSlotDto? Slot);

/// <summary>
/// Result of batch-simulating multiple eligible parking slot sensors within a lot.
/// </summary>
/// <param name="LotCode">Target parking lot code.</param>
/// <param name="RequestedCount">Requested simulation count.</param>
/// <param name="SimulatedCount">Actual count of eligible slots simulated.</param>
/// <param name="Results">Per-slot simulation outcomes.</param>
public sealed record SensorBatchSimulationResultDto(
    string LotCode,
    int RequestedCount,
    int SimulatedCount,
    IReadOnlyList<SensorSimulationResultDto> Results);

internal static class SensorUseCaseHelpers
{
    /// <summary>
    /// Resolves a parking lot by explicit identifier or code, or returns the default active lot when allowed.
    /// </summary>
    public static async Task<ParkingLot?> ResolveLotAsync(
        IParkingLotRepository lotRepository,
        Guid? lotId,
        string? lotCode,
        bool allowDefaultFirstLot,
        CancellationToken cancellationToken)
    {
        if (lotId.HasValue && lotId.Value != Guid.Empty)
        {
            return await lotRepository.GetSummaryAsync(lotId.Value, cancellationToken)
                ?? await lotRepository.GetByIdAsync(lotId.Value, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(lotCode))
        {
            var trimmed = lotCode.Trim();
            if (Guid.TryParse(trimmed, out var parsedId))
            {
                return await lotRepository.GetSummaryAsync(parsedId, cancellationToken)
                    ?? await lotRepository.GetByIdAsync(parsedId, cancellationToken);
            }

            return await lotRepository.GetByCodeAsync(trimmed, cancellationToken);
        }

        if (!allowDefaultFirstLot)
        {
            return null;
        }

        var lots = await lotRepository.GetAllAsync(cancellationToken);
        return lots.FirstOrDefault(l => l.IsActive) ?? lots.FirstOrDefault();
    }

    /// <summary>
    /// Builds an MQTT telemetry topic matching the system convention.
    /// </summary>
    public static string BuildTopic(string lotCode, string slotCode) =>
        SensorTopicHelper.BuildTopic(lotCode, slotCode);

    /// <summary>
    /// Determines whether an automatic or batch simulator may toggle the given slot without violating Booking, Session, or Maintenance invariants.
    /// </summary>
    public static bool IsEligibleForSimulation(ParkingSlot slot, DateTime nowUtc)
    {
        if (!slot.IsActive || slot.Floor?.Status == FloorStatus.Maintenance)
        {
            return false;
        }

        if (slot.Status is SlotStatus.Maintenance or SlotStatus.Unavailable or SlotStatus.Reserved)
        {
            return false;
        }

        if (slot.ReservedByUserId.HasValue && (slot.ReservedUntil == null || slot.ReservedUntil.Value > nowUtc))
        {
            return false;
        }

        if (slot.Status == SlotStatus.Occupied && !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber))
        {
            return false;
        }

        return slot.Status is SlotStatus.Available or SlotStatus.Occupied;
    }

    /// <summary>
    /// Aggregates per-status counts from loaded slots for surge pricing recalculation.
    /// </summary>
    public static LotSlotCounts ComputeCounts(IReadOnlyCollection<ParkingSlot> slots)
    {
        int available = 0, reserved = 0, occupied = 0, maintenance = 0, unavailable = 0;
        foreach (var slot in slots)
        {
            switch (slot.GetEffectiveStatus())
            {
                case SlotStatus.Available: available++; break;
                case SlotStatus.Reserved: reserved++; break;
                case SlotStatus.Occupied: occupied++; break;
                case SlotStatus.Maintenance: maintenance++; break;
                case SlotStatus.Unavailable: unavailable++; break;
            }
        }

        return new LotSlotCounts(slots.Count, available, reserved, occupied, maintenance, unavailable);
    }

    /// <summary>
    /// Resolves both target parking lot and slot for operator simulation or ingestion APIs.
    /// Rejects ambiguous lot-less slot codes with <see cref="ConflictException"/>.
    /// </summary>
    public static async Task<(ParkingLot Lot, ParkingSlot Slot)> ResolveLotAndSlotAsync(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        Guid? lotId,
        string? lotCode,
        string slotCode,
        CancellationToken cancellationToken)
    {
        var hasExplicitLot = (lotId.HasValue && lotId.Value != Guid.Empty) || !string.IsNullOrWhiteSpace(lotCode);
        if (hasExplicitLot)
        {
            var resolvedLot = await ResolveLotAsync(lotRepository, lotId, lotCode, allowDefaultFirstLot: false, cancellationToken)
                ?? throw new KeyNotFoundException(ParkingLotMessages.LotNotFound);

            var slotInLot = await slotRepository.GetByCodeInLotAsync(resolvedLot.Id, slotCode, cancellationToken)
                ?? throw new KeyNotFoundException(ParkingStructureMessages.SlotNotFound);

            return (resolvedLot, slotInLot);
        }

        var codeCount = await slotRepository.CountByCodeAsync(slotCode, cancellationToken);
        if (codeCount == 0)
        {
            throw new KeyNotFoundException(ParkingStructureMessages.SlotNotFound);
        }

        if (codeCount > 1)
        {
            throw new ConflictException(string.Format(ParkingStructureMessages.SlotCodeAmbiguous, slotCode));
        }

        var singleSlot = await slotRepository.GetByCodeAsync(slotCode, cancellationToken)
            ?? throw new KeyNotFoundException(ParkingStructureMessages.SlotNotFound);

        var parentLot = await lotRepository.GetSummaryAsync(singleSlot.ParkingLotId, cancellationToken)
            ?? throw new KeyNotFoundException(ParkingLotMessages.LotNotFound);

        return (parentLot, singleSlot);
    }
}

/// <summary>
/// Processes an incoming IoT sensor telemetry reading while enforcing cross-service consistency guards.
/// </summary>
/// <param name="Payload">Normalized sensor telemetry payload.</param>
/// <param name="Source">Origin channel (<c>MQTT</c> or <c>API</c>).</param>
/// <param name="Topic">Optional raw MQTT topic for diagnostics.</param>
/// <param name="RecordTelemetryEvent">True to append the outcome to the telemetry ring buffer.</param>
public sealed record ProcessSensorTelemetryCommand(
    SensorTelemetryPayload Payload,
    string Source = "MQTT",
    string? Topic = null,
    bool RecordTelemetryEvent = true) : IRequest<SensorTelemetryProcessResult>;

/// <summary>
/// Handles <see cref="ProcessSensorTelemetryCommand"/>.
/// </summary>
public sealed class ProcessSensorTelemetryHandler : IRequestHandler<ProcessSensorTelemetryCommand, SensorTelemetryProcessResult>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;
    private readonly ISender _sender;
    private readonly ILotStatusChangedNotifier? _notifier;
    private readonly ISensorTelemetryFeed? _telemetryFeed;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ProcessSensorTelemetryHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ProcessSensorTelemetryHandler"/>.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="slotRepository">Parking slot repository.</param>
    /// <param name="pricingRepository">Lot pricing repository for surge state updates.</param>
    /// <param name="sender">MediatR sender for delegating locked status updates.</param>
    /// <param name="timeProvider">Time provider for UTC clock checks.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="notifier">Optional real-time SignalR notifier.</param>
    /// <param name="telemetryFeed">Optional bounded in-memory telemetry feed.</param>
    public ProcessSensorTelemetryHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository,
        ISender sender,
        TimeProvider timeProvider,
        ILogger<ProcessSensorTelemetryHandler> logger,
        ILotStatusChangedNotifier? notifier = null,
        ISensorTelemetryFeed? telemetryFeed = null)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
        _sender = sender;
        _timeProvider = timeProvider;
        _logger = logger;
        _notifier = notifier;
        _telemetryFeed = telemetryFeed;
    }

    /// <summary>
    /// Validates cross-service guards, delegates slot transition to <see cref="UpdateSlotStatusCommand"/>,
    /// refreshes dynamic surge pricing state, records telemetry diagnostics, and broadcasts floor capacity updates.
    /// </summary>
    /// <param name="request">Telemetry processing command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Outcome describing whether the update was applied, guarded, or deduplicated.</returns>
    public async Task<SensorTelemetryProcessResult> Handle(ProcessSensorTelemetryCommand request, CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var payload = request.Payload;
        if (string.IsNullOrWhiteSpace(payload.SlotCode))
        {
            var invalidResult = new SensorTelemetryProcessResult(false, false, "INVALID_SLOT_CODE", null);
            RecordFeedEntry(request, payload, null, null, nowUtc, invalidResult);
            return invalidResult;
        }

        var slotCode = payload.SlotCode.Trim().ToUpperInvariant();
        var (lot, slot) = await ResolveTargetSlotAsync(payload.LotId, payload.LotCode, slotCode, cancellationToken);
        if (slot == null)
        {
            _logger.LogWarning("Ignoring sensor telemetry for unknown slot {SlotCode} (LotCode={LotCode}, LotId={LotId}).", slotCode, payload.LotCode, payload.LotId);
            var notFoundResult = new SensorTelemetryProcessResult(false, false, "SLOT_NOT_FOUND", null);
            RecordFeedEntry(request, payload, lot, null, nowUtc, notFoundResult);
            return notFoundResult;
        }

        if (lot != null && !lot.IsActive)
        {
            var inactiveResult = new SensorTelemetryProcessResult(false, true, "LOT_INACTIVE", null);
            RecordFeedEntry(request, payload, lot, slot, nowUtc, inactiveResult);
            return inactiveResult;
        }

        var guardOutcome = EvaluateConsistencyGuards(slot, payload.Occupied, nowUtc);
        if (guardOutcome != null)
        {
            _logger.LogDebug(
                "Sensor telemetry skipped for slot {SlotCode} in lot {LotId}: {Reason}",
                slot.SlotCode, slot.ParkingLotId, guardOutcome.Reason);
            RecordFeedEntry(request, payload, lot, slot, nowUtc, guardOutcome);
            return guardOutcome;
        }

        var targetStatus = payload.Occupied ? SlotStatus.Occupied : SlotStatus.Available;
        var sensorLabel = string.IsNullOrWhiteSpace(payload.SensorId) ? $"SNS-{slot.SlotCode}" : payload.SensorId.Trim();
        var occupancyLabel = SensorTelemetryParser.ToOccupancyLabel(payload.Occupied);
        var distanceSuffix = payload.DistanceCm.HasValue ? $" (distance={payload.DistanceCm.Value:F1}cm)" : string.Empty;
        var reason = $"IoT Sensor {sensorLabel}: {occupancyLabel} (occupied={payload.Occupied}){distanceSuffix}";

        var updated = await _sender.Send(
            new UpdateSlotStatusCommand(
                slot.Id.ToString(),
                targetStatus,
                PlateNumber: payload.Occupied ? payload.PlateNumber : null,
                Reason: reason,
                LotId: slot.ParkingLotId,
                Caller: null),
            cancellationToken);

        await SynchronizeLotCapacityAndPricingAsync(lot, slot, nowUtc, cancellationToken);

        var appliedResult = new SensorTelemetryProcessResult(true, false, "APPLIED", updated);
        RecordFeedEntry(request, payload, lot, slot, nowUtc, appliedResult);
        return appliedResult;
    }

    private void RecordFeedEntry(
        ProcessSensorTelemetryCommand request,
        SensorTelemetryPayload payload,
        ParkingLot? lot,
        ParkingSlot? slot,
        DateTime nowUtc,
        SensorTelemetryProcessResult result)
    {
        if (!request.RecordTelemetryEvent || _telemetryFeed == null)
        {
            return;
        }

        var resolvedSlotCode = slot?.SlotCode ?? payload.SlotCode.Trim().ToUpperInvariant();
        var resolvedLotCode = lot?.Code ?? payload.LotCode;
        var resolvedLotId = lot?.Id ?? slot?.ParkingLotId ?? payload.LotId;
        var topic = string.IsNullOrWhiteSpace(request.Topic)
            ? SensorUseCaseHelpers.BuildTopic(resolvedLotCode ?? "default", resolvedSlotCode)
            : request.Topic.Trim();

        _telemetryFeed.Record(new SensorTelemetryEventLogDto(
            Guid.NewGuid(),
            new DateTimeOffset(nowUtc, TimeSpan.Zero),
            string.IsNullOrWhiteSpace(request.Source) ? "MQTT" : request.Source.Trim().ToUpperInvariant(),
            topic,
            string.IsNullOrWhiteSpace(payload.SensorId) ? $"SNS-{resolvedSlotCode}" : payload.SensorId.Trim(),
            resolvedLotCode,
            resolvedLotId,
            resolvedSlotCode,
            payload.Occupied,
            SensorTelemetryParser.ToOccupancyLabel(payload.Occupied),
            payload.DistanceCm,
            payload.BatteryPercent,
            result.Applied,
            result.Guarded,
            result.Reason));
    }

    private async Task<(ParkingLot? Lot, ParkingSlot? Slot)> ResolveTargetSlotAsync(
        Guid? lotId,
        string? lotCode,
        string slotCode,
        CancellationToken cancellationToken)
    {
        var lot = await SensorUseCaseHelpers.ResolveLotAsync(_lotRepository, lotId, lotCode, allowDefaultFirstLot: false, cancellationToken);
        if (lot != null)
        {
            var slotInLot = await _slotRepository.GetByCodeInLotAsync(lot.Id, slotCode, cancellationToken);
            return (lot, slotInLot);
        }

        if (!string.IsNullOrWhiteSpace(lotCode) || (lotId.HasValue && lotId.Value != Guid.Empty))
        {
            return (null, null);
        }

        var matches = await _slotRepository.CountByCodeAsync(slotCode, cancellationToken);
        if (matches != 1)
        {
            return (null, null);
        }

        var unambiguousSlot = await _slotRepository.GetByCodeAsync(slotCode, cancellationToken);
        if (unambiguousSlot == null)
        {
            return (null, null);
        }

        var resolvedLot = await _lotRepository.GetSummaryAsync(unambiguousSlot.ParkingLotId, cancellationToken);
        return (resolvedLot, unambiguousSlot);
    }

    private static SensorTelemetryProcessResult? EvaluateConsistencyGuards(ParkingSlot slot, bool occupied, DateTime nowUtc)
    {
        if (!slot.IsActive ||
            slot.Status is SlotStatus.Maintenance or SlotStatus.Unavailable ||
            (occupied && slot.Floor?.Status == FloorStatus.Maintenance))
        {
            return new SensorTelemetryProcessResult(false, true, "SLOT_OR_FLOOR_UNDER_MAINTENANCE", null);
        }

        var hasActiveBookingHold = slot.ReservedByUserId.HasValue &&
                                   (slot.ReservedUntil == null || slot.ReservedUntil.Value > nowUtc);
        if (slot.Status == SlotStatus.Reserved && (hasActiveBookingHold || !occupied))
        {
            return new SensorTelemetryProcessResult(false, true, "SLOT_HELD_BY_ACTIVE_RESERVATION", null);
        }

        if (!occupied && slot.Status == SlotStatus.Occupied && !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber))
        {
            return new SensorTelemetryProcessResult(false, true, "SLOT_HELD_BY_ACTIVE_SESSION", null);
        }

        var targetStatus = occupied ? SlotStatus.Occupied : SlotStatus.Available;
        if (slot.Status == targetStatus)
        {
            return new SensorTelemetryProcessResult(false, false, "IDEMPOTENT_NO_OP", null);
        }

        return null;
    }

    private async Task SynchronizeLotCapacityAndPricingAsync(
        ParkingLot? lot,
        ParkingSlot changedSlot,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            var lotSlots = (await _slotRepository.GetSlotsOfLotAsync(changedSlot.ParkingLotId, null, cancellationToken)).ToList();
            if (lotSlots.Count == 0)
            {
                return;
            }

            var floorSlots = lotSlots.Where(s => s.FloorId == changedSlot.FloorId).ToList();
            var availableOnFloor = floorSlots.Count(s => s.GetEffectiveStatus() == SlotStatus.Available);

            if (_notifier != null)
            {
                await _notifier.NotifyFloorCapacityChangedAsync(
                    changedSlot.FloorId,
                    availableOnFloor,
                    floorSlots.Count,
                    cancellationToken);
            }

            if (lot != null)
            {
                var policy = await _pricingRepository.GetEffectiveAsync(lot.Id, nowUtc, cancellationToken);
                var terms = policy?.Terms ?? PricingTerms.Default;
                var counts = SensorUseCaseHelpers.ComputeCounts(lotSlots);
                await new OccupancySurgeTracker(_lotRepository, _slotRepository, _pricingRepository)
                    .RefreshAsync(lot.Id, lot.OccupancySurgeActive, terms, counts, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Post-telemetry capacity/surge refresh skipped for lot {LotId}.", changedSlot.ParkingLotId);
        }
    }
}

/// <summary>
/// Queries the EMQX broker connection and sensor simulation status, enforcing per-lot access for non-admin callers.
/// </summary>
/// <param name="Caller">Authenticated caller context.</param>
/// <param name="LotIdOrCode">Optional parking lot ID or code filter.</param>
public sealed record GetSensorSystemStatusQuery(
    LotCaller Caller,
    string? LotIdOrCode = null) : IRequest<MqttSensorStatusDto>;

/// <summary>
/// Handles <see cref="GetSensorSystemStatusQuery"/>.
/// </summary>
public sealed class GetSensorSystemStatusHandler : IRequestHandler<GetSensorSystemStatusQuery, MqttSensorStatusDto>
{
    private readonly IMqttSensorPublisher _publisher;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _assignments;
    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Initializes a new instance of <see cref="GetSensorSystemStatusHandler"/>.
    /// </summary>
    /// <param name="publisher">MQTT publisher service.</param>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="assignments">Staff assignment repository.</param>
    /// <param name="lotAccess">Role/lot access checker.</param>
    public GetSensorSystemStatusHandler(
        IMqttSensorPublisher publisher,
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository assignments,
        LotAccess lotAccess)
    {
        _publisher = publisher;
        _lotRepository = lotRepository;
        _assignments = assignments;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Validates caller authorization for the requested lot (or any operating lot for non-admins) and returns MQTT status.
    /// </summary>
    /// <param name="request">Status query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>MQTT broker connectivity and simulation status snapshot.</returns>
    public async Task<MqttSensorStatusDto> Handle(GetSensorSystemStatusQuery request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.LotIdOrCode))
        {
            var lot = await SensorUseCaseHelpers.ResolveLotAsync(_lotRepository, null, request.LotIdOrCode, allowDefaultFirstLot: false, cancellationToken)
                ?? throw new KeyNotFoundException(ParkingLotMessages.LotNotFound);

            if (!await _lotAccess.CanOperateAsync(request.Caller, lot.Id, cancellationToken))
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }
        }
        else if (!request.Caller.IsAdmin)
        {
            var hasManagedLot = request.Caller.IsManager &&
                (await _lotRepository.GetAllAsync(cancellationToken)).Any(l => l.IsActive && l.ManagerId == request.Caller.UserId);
            var hasDutyLot = request.Caller.IsStaff &&
                (await _assignments.GetActiveAssignmentsByStaffIdAsync(request.Caller.UserId, cancellationToken)).Count > 0;

            if (!hasManagedLot && !hasDutyLot)
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }
        }

        return _publisher.GetStatus();
    }
}

/// <summary>
/// Simulates a single IoT sensor telemetry message for a slot, enforcing per-lot authorization via <see cref="LotAccess"/>.
/// </summary>
/// <param name="LotCode">Optional parking lot code.</param>
/// <param name="LotId">Optional parking lot identifier.</param>
/// <param name="SlotCode">Target slot code.</param>
/// <param name="Occupied">Simulated occupied state.</param>
/// <param name="DistanceCm">Optional ultrasonic distance reading in cm.</param>
/// <param name="BatteryPercent">Optional battery percentage.</param>
/// <param name="PlateNumber">Optional license plate.</param>
/// <param name="Caller">Authenticated caller context.</param>
public sealed record SimulateSensorEventCommand(
    string? LotCode,
    Guid? LotId,
    string SlotCode,
    bool Occupied,
    double? DistanceCm,
    int? BatteryPercent,
    string? PlateNumber,
    LotCaller Caller) : IRequest<SensorSimulationResultDto>;

/// <summary>
/// Handles <see cref="SimulateSensorEventCommand"/>.
/// </summary>
public sealed class SimulateSensorEventHandler : IRequestHandler<SimulateSensorEventCommand, SensorSimulationResultDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly LotAccess _lotAccess;
    private readonly IMqttSensorPublisher _publisher;
    private readonly ISender _sender;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="SimulateSensorEventHandler"/>.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="slotRepository">Parking slot repository.</param>
    /// <param name="lotAccess">Per-lot role authorization checker.</param>
    /// <param name="publisher">MQTT telemetry publisher.</param>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public SimulateSensorEventHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        LotAccess lotAccess,
        IMqttSensorPublisher publisher,
        ISender sender,
        TimeProvider timeProvider)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _lotAccess = lotAccess;
        _publisher = publisher;
        _sender = sender;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Authorizes the caller against the target lot, publishes telemetry to EMQX, and applies guarded state processing.
    /// </summary>
    /// <param name="request">Simulation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Detailed result of the MQTT publish and slot update.</returns>
    public async Task<SensorSimulationResultDto> Handle(SimulateSensorEventCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SlotCode))
        {
            throw new BusinessRuleException(ParkingStructureMessages.SlotIdsRequired);
        }

        var normalizedSlotCode = request.SlotCode.Trim().ToUpperInvariant();
        var (lot, slot) = await SensorUseCaseHelpers.ResolveLotAndSlotAsync(
            _lotRepository,
            _slotRepository,
            request.LotId,
            request.LotCode,
            normalizedSlotCode,
            cancellationToken);

        if (!await _lotAccess.CanOperateAsync(request.Caller, lot.Id, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        var payload = new SensorTelemetryPayload(
            SensorId: $"SNS-{slot.SlotCode}",
            LotCode: lot.Code,
            LotId: lot.Id,
            SlotCode: slot.SlotCode,
            Occupied: request.Occupied,
            DistanceCm: request.DistanceCm ?? (request.Occupied ? 38.5 : 220.0),
            BatteryPercent: request.BatteryPercent ?? 98,
            PlateNumber: request.PlateNumber,
            Timestamp: _timeProvider.GetUtcNow());

        var topic = SensorUseCaseHelpers.BuildTopic(lot.Code, slot.SlotCode);
        var published = await _publisher.PublishSensorTelemetryAsync(payload, cancellationToken);
        var processResult = await _sender.Send(new ProcessSensorTelemetryCommand(payload, "API", topic), cancellationToken);

        return new SensorSimulationResultDto(
            published,
            processResult.Applied,
            processResult.Guarded,
            processResult.Reason,
            topic,
            payload,
            processResult.UpdatedSlot);
    }
}

/// <summary>
/// Queries recent IoT telemetry events processed by the MQTT subscriber or telemetry API, scoped by <see cref="LotAccess"/>.
/// </summary>
/// <param name="Caller">Authenticated caller context.</param>
/// <param name="LotIdOrCode">Optional lot ID or code filter.</param>
/// <param name="Limit">Maximum records to return (1..50, default 20).</param>
public sealed record GetSensorTelemetryEventsQuery(
    LotCaller Caller,
    string? LotIdOrCode = null,
    int Limit = 20) : IRequest<IReadOnlyList<SensorTelemetryEventLogDto>>;

/// <summary>
/// Handles <see cref="GetSensorTelemetryEventsQuery"/>.
/// </summary>
public sealed class GetSensorTelemetryEventsHandler
    : IRequestHandler<GetSensorTelemetryEventsQuery, IReadOnlyList<SensorTelemetryEventLogDto>>
{
    private readonly ISensorTelemetryFeed _telemetryFeed;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _assignments;
    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Initializes a new instance of <see cref="GetSensorTelemetryEventsHandler"/>.
    /// </summary>
    public GetSensorTelemetryEventsHandler(
        ISensorTelemetryFeed telemetryFeed,
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository assignments,
        LotAccess lotAccess)
    {
        _telemetryFeed = telemetryFeed;
        _lotRepository = lotRepository;
        _assignments = assignments;
        _lotAccess = lotAccess;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SensorTelemetryEventLogDto>> Handle(
        GetSensorTelemetryEventsQuery request,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.LotIdOrCode))
        {
            var lot = await SensorUseCaseHelpers.ResolveLotAsync(
                _lotRepository,
                null,
                request.LotIdOrCode,
                allowDefaultFirstLot: false,
                cancellationToken) ?? throw new KeyNotFoundException(ParkingLotMessages.LotNotFound);

            if (!await _lotAccess.CanOperateAsync(request.Caller, lot.Id, cancellationToken))
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }

            return _telemetryFeed.GetRecent(filterLotId: lot.Id, filterLotCode: lot.Code, limit: request.Limit);
        }

        if (request.Caller.IsAdmin)
        {
            return _telemetryFeed.GetRecent(limit: request.Limit);
        }

        var allLots = await _lotRepository.GetAllAsync(cancellationToken);
        var allowedLotIds = new HashSet<Guid>();
        var allowedLotCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (request.Caller.IsManager)
        {
            foreach (var lot in allLots.Where(l => l.IsActive && l.ManagerId == request.Caller.UserId))
            {
                allowedLotIds.Add(lot.Id);
                allowedLotCodes.Add(lot.Code);
            }
        }

        if (request.Caller.IsStaff)
        {
            var activeAssignments = await _assignments.GetActiveAssignmentsByStaffIdAsync(request.Caller.UserId, cancellationToken);
            var activeIds = activeAssignments.Select(a => a.ParkingLotId).ToHashSet();
            foreach (var lot in allLots.Where(l => activeIds.Contains(l.Id)))
            {
                allowedLotIds.Add(lot.Id);
                allowedLotCodes.Add(lot.Code);
            }
        }

        if (allowedLotIds.Count == 0)
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        return _telemetryFeed.GetRecent(allowedLotIds, allowedLotCodes, limit: request.Limit);
    }
}

/// <summary>
/// Ingests an IoT telemetry payload supporting "Có xe"/"Trống", boolean, integer, or ultrasonic distance signals.
/// </summary>
public sealed record IngestSensorTelemetryCommand(
    string? LotCode,
    Guid? LotId,
    string SlotCode,
    string? SensorId,
    bool? Occupied,
    string? Status,
    double? DistanceCm,
    int? BatteryPercent,
    bool PublishToBroker,
    LotCaller Caller) : IRequest<SensorSimulationResultDto>;

/// <summary>
/// Handles <see cref="IngestSensorTelemetryCommand"/>.
/// </summary>
public sealed class IngestSensorTelemetryHandler
    : IRequestHandler<IngestSensorTelemetryCommand, SensorSimulationResultDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly LotAccess _lotAccess;
    private readonly IMqttSensorPublisher _publisher;
    private readonly ISender _sender;
    private readonly TimeProvider _timeProvider;
    private readonly IMqttSensorSubscriber? _subscriber;

    /// <summary>
    /// Initializes a new instance of <see cref="IngestSensorTelemetryHandler"/>.
    /// </summary>
    public IngestSensorTelemetryHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        LotAccess lotAccess,
        IMqttSensorPublisher publisher,
        ISender sender,
        TimeProvider timeProvider,
        IMqttSensorSubscriber? subscriber = null)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _lotAccess = lotAccess;
        _publisher = publisher;
        _sender = sender;
        _timeProvider = timeProvider;
        _subscriber = subscriber;
    }

    /// <inheritdoc />
    public async Task<SensorSimulationResultDto> Handle(IngestSensorTelemetryCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SlotCode))
        {
            throw new BusinessRuleException(ParkingStructureMessages.SlotIdsRequired);
        }

        var threshold = _subscriber?.GetOccupancyDistanceThresholdCm() ?? SensorTelemetryParser.DefaultOccupancyDistanceThresholdCm;
        if (!SensorTelemetryParser.TryResolveSignal(
                request.Occupied,
                request.Status,
                request.DistanceCm,
                threshold,
                out var resolvedOccupied,
                out var failureReason))
        {
            throw new BusinessRuleException(
                failureReason == "MISSING_SIGNAL"
                    ? ParkingStructureMessages.SensorTelemetrySignalRequired
                    : ParkingStructureMessages.SensorTelemetrySignalInvalid);
        }

        var normalizedSlotCode = request.SlotCode.Trim().ToUpperInvariant();
        var (lot, slot) = await SensorUseCaseHelpers.ResolveLotAndSlotAsync(
            _lotRepository,
            _slotRepository,
            request.LotId,
            request.LotCode,
            normalizedSlotCode,
            cancellationToken);

        if (!await _lotAccess.CanOperateAsync(request.Caller, lot.Id, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        var sensorId = string.IsNullOrWhiteSpace(request.SensorId) ? $"SNS-{slot.SlotCode}" : request.SensorId.Trim();
        var payload = new SensorTelemetryPayload(
            SensorId: sensorId,
            LotCode: lot.Code,
            LotId: lot.Id,
            SlotCode: slot.SlotCode,
            Occupied: resolvedOccupied,
            DistanceCm: request.DistanceCm,
            BatteryPercent: request.BatteryPercent,
            PlateNumber: null,
            Timestamp: _timeProvider.GetUtcNow());

        var topic = SensorUseCaseHelpers.BuildTopic(lot.Code, slot.SlotCode);
        var published = request.PublishToBroker && await _publisher.PublishSensorTelemetryAsync(payload, cancellationToken);
        var processResult = await _sender.Send(new ProcessSensorTelemetryCommand(payload, "API", topic), cancellationToken);

        return new SensorSimulationResultDto(
            published,
            processResult.Applied,
            processResult.Guarded,
            processResult.Reason,
            topic,
            payload,
            processResult.UpdatedSlot);
    }
}

/// <summary>
/// Batch-simulates multiple eligible sensor transitions within a parking lot while protecting active reservations and sessions.
/// </summary>
/// <param name="LotCode">Optional parking lot code.</param>
/// <param name="LotId">Optional parking lot identifier.</param>
/// <param name="FloorNumber">Optional floor number filter.</param>
/// <param name="Count">Maximum slots to simulate (clamped 1..50).</param>
/// <param name="Occupied">Optional target occupancy state; null toggles each slot's current state.</param>
/// <param name="Caller">Authenticated caller context.</param>
public sealed record SimulateSensorBatchCommand(
    string? LotCode,
    Guid? LotId,
    int? FloorNumber,
    int Count,
    bool? Occupied,
    LotCaller Caller) : IRequest<SensorBatchSimulationResultDto>;

/// <summary>
/// Handles <see cref="SimulateSensorBatchCommand"/>.
/// </summary>
public sealed class SimulateSensorBatchHandler : IRequestHandler<SimulateSensorBatchCommand, SensorBatchSimulationResultDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly LotAccess _lotAccess;
    private readonly IMqttSensorPublisher _publisher;
    private readonly ISender _sender;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="SimulateSensorBatchHandler"/>.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="slotRepository">Parking slot repository.</param>
    /// <param name="lotAccess">Per-lot role authorization checker.</param>
    /// <param name="publisher">MQTT telemetry publisher.</param>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public SimulateSensorBatchHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        LotAccess lotAccess,
        IMqttSensorPublisher publisher,
        ISender sender,
        TimeProvider timeProvider)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _lotAccess = lotAccess;
        _publisher = publisher;
        _sender = sender;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Selects eligible unguarded slots in the authorized lot, publishes telemetry events, and returns batch outcomes.
    /// </summary>
    /// <param name="request">Batch simulation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Batch simulation summary.</returns>
    public async Task<SensorBatchSimulationResultDto> Handle(SimulateSensorBatchCommand request, CancellationToken cancellationToken)
    {
        var lot = await SensorUseCaseHelpers.ResolveLotAsync(
            _lotRepository,
            request.LotId,
            request.LotCode,
            allowDefaultFirstLot: true,
            cancellationToken) ?? throw new KeyNotFoundException(ParkingLotMessages.LotNotFound);

        if (!await _lotAccess.CanOperateAsync(request.Caller, lot.Id, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var slots = await _slotRepository.GetSlotsOfLotAsync(lot.Id, request.FloorNumber, cancellationToken);
        var limit = Math.Clamp(request.Count <= 0 ? 5 : request.Count, 1, 50);

        var eligible = slots
            .Where(s => SensorUseCaseHelpers.IsEligibleForSimulation(s, nowUtc))
            .Where(s => !request.Occupied.HasValue ||
                        (request.Occupied.Value ? s.Status == SlotStatus.Available : s.Status == SlotStatus.Occupied))
            .OrderBy(_ => Random.Shared.Next())
            .Take(limit)
            .ToList();

        var results = new List<SensorSimulationResultDto>(eligible.Count);
        foreach (var slot in eligible)
        {
            var nextOccupied = request.Occupied ?? (slot.Status == SlotStatus.Available);
            var payload = new SensorTelemetryPayload(
                SensorId: $"SNS-{slot.SlotCode}",
                LotCode: lot.Code,
                LotId: lot.Id,
                SlotCode: slot.SlotCode,
                Occupied: nextOccupied,
                DistanceCm: nextOccupied ? 41.0 : 215.0,
                BatteryPercent: 97,
                PlateNumber: null,
                Timestamp: _timeProvider.GetUtcNow());

            var topic = SensorUseCaseHelpers.BuildTopic(lot.Code, slot.SlotCode);
            var published = await _publisher.PublishSensorTelemetryAsync(payload, cancellationToken);
            var processResult = await _sender.Send(new ProcessSensorTelemetryCommand(payload, "API", topic), cancellationToken);

            results.Add(new SensorSimulationResultDto(
                published,
                processResult.Applied,
                processResult.Guarded,
                processResult.Reason,
                topic,
                payload,
                processResult.UpdatedSlot));
        }

        return new SensorBatchSimulationResultDto(lot.Code, limit, results.Count, results);
    }
}

/// <summary>
/// Enables or disables periodic background sensor simulation for Admin or an owning Manager.
/// </summary>
/// <param name="Enabled">True to enable periodic simulation; false to stop.</param>
/// <param name="IntervalSeconds">Optional interval override in seconds.</param>
/// <param name="LotCode">Optional parking lot code filter (required for Managers).</param>
/// <param name="LotId">Optional parking lot ID filter.</param>
/// <param name="Caller">Authenticated caller context.</param>
public sealed record ConfigureSensorAutoSimulationCommand(
    bool Enabled,
    int? IntervalSeconds,
    string? LotCode,
    Guid? LotId,
    LotCaller Caller) : IRequest<MqttSensorStatusDto>;

/// <summary>
/// Handles <see cref="ConfigureSensorAutoSimulationCommand"/>.
/// </summary>
public sealed class ConfigureSensorAutoSimulationHandler : IRequestHandler<ConfigureSensorAutoSimulationCommand, MqttSensorStatusDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly LotAccess _lotAccess;
    private readonly IMqttSensorPublisher _publisher;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfigureSensorAutoSimulationHandler"/>.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="lotAccess">Role and ownership checker.</param>
    /// <param name="publisher">MQTT telemetry publisher.</param>
    public ConfigureSensorAutoSimulationHandler(
        IParkingLotRepository lotRepository,
        LotAccess lotAccess,
        IMqttSensorPublisher publisher)
    {
        _lotRepository = lotRepository;
        _lotAccess = lotAccess;
        _publisher = publisher;
    }

    /// <summary>
    /// Verifies that only Admins (any scope) or Managers of the specified lot may toggle background auto-simulation.
    /// </summary>
    /// <param name="request">Auto-simulation configuration command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated MQTT status snapshot.</returns>
    public async Task<MqttSensorStatusDto> Handle(ConfigureSensorAutoSimulationCommand request, CancellationToken cancellationToken)
    {
        var hasExplicitLot = (request.LotId.HasValue && request.LotId.Value != Guid.Empty) || !string.IsNullOrWhiteSpace(request.LotCode);

        if (!request.Caller.IsAdmin)
        {
            if (!request.Caller.IsManager)
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }

            if (!hasExplicitLot)
            {
                throw new ForbiddenException(ParkingStructureMessages.AutoSimulationRequiresLotForManager);
            }
        }

        string? resolvedLotCode = null;
        if (hasExplicitLot)
        {
            var lot = await SensorUseCaseHelpers.ResolveLotAsync(_lotRepository, request.LotId, request.LotCode, allowDefaultFirstLot: false, cancellationToken)
                ?? throw new KeyNotFoundException(ParkingLotMessages.LotNotFound);

            if (!await _lotAccess.CanManageAsync(request.Caller, lot.Id, cancellationToken))
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }

            resolvedLotCode = lot.Code;
        }

        return _publisher.ConfigureAutoSimulation(request.Enabled, request.IntervalSeconds, resolvedLotCode);
    }
}

/// <summary>
/// Executes a single periodic auto-simulation tick when background simulation is active.
/// </summary>
/// <param name="LotCode">Optional lot code scoping the random slot selection.</param>
public sealed record RunAutoSimulationTickCommand(string? LotCode = null) : IRequest<bool>;

/// <summary>
/// Handles <see cref="RunAutoSimulationTickCommand"/>.
/// </summary>
public sealed class RunAutoSimulationTickHandler : IRequestHandler<RunAutoSimulationTickCommand, bool>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IMqttSensorPublisher _publisher;
    private readonly ISender _sender;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="RunAutoSimulationTickHandler"/>.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="slotRepository">Parking slot repository.</param>
    /// <param name="publisher">MQTT telemetry publisher.</param>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public RunAutoSimulationTickHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        IMqttSensorPublisher publisher,
        ISender sender,
        TimeProvider timeProvider)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _publisher = publisher;
        _sender = sender;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Selects one unguarded slot in an active lot, publishes a toggled telemetry event to EMQX, and applies it if needed.
    /// </summary>
    /// <param name="request">Tick command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when a telemetry message was generated; otherwise false.</returns>
    public async Task<bool> Handle(RunAutoSimulationTickCommand request, CancellationToken cancellationToken)
    {
        var lot = await SensorUseCaseHelpers.ResolveLotAsync(
            _lotRepository,
            null,
            request.LotCode,
            allowDefaultFirstLot: true,
            cancellationToken);

        if (lot == null || !lot.IsActive)
        {
            return false;
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var slots = await _slotRepository.GetSlotsOfLotAsync(lot.Id, null, cancellationToken);
        var candidates = slots.Where(s => SensorUseCaseHelpers.IsEligibleForSimulation(s, nowUtc)).ToList();
        if (candidates.Count == 0)
        {
            return false;
        }

        var chosen = candidates[Random.Shared.Next(candidates.Count)];
        var nextOccupied = chosen.Status == SlotStatus.Available;
        var payload = new SensorTelemetryPayload(
            SensorId: $"SNS-{chosen.SlotCode}",
            LotCode: lot.Code,
            LotId: lot.Id,
            SlotCode: chosen.SlotCode,
            Occupied: nextOccupied,
            DistanceCm: nextOccupied ? 36.0 : 210.0,
            BatteryPercent: 95,
            PlateNumber: null,
            Timestamp: _timeProvider.GetUtcNow());

        var topic = SensorUseCaseHelpers.BuildTopic(lot.Code, chosen.SlotCode);
        await _publisher.PublishSensorTelemetryAsync(payload, cancellationToken);
        await _sender.Send(new ProcessSensorTelemetryCommand(payload, "AUTO_SIM", topic), cancellationToken);
        return true;
    }
}
