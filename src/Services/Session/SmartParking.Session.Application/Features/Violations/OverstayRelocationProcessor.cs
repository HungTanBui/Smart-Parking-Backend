using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.Application.Features.Violations;

/// <summary>
/// Sweeps active sessions whose booked end time has passed and creates overstay relocation orders,
/// holding a penalty slot and alerting staff/drivers.
/// </summary>
public sealed class OverstayRelocationProcessor
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly ISlotViolationRepository _violationRepository;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly INotificationSender _notificationSender;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<OverstayRelocationProcessor> _logger;
    private readonly TimeProvider _time;
    private readonly OverstayMonitorOptions _options;
    private readonly IAuditTrail? _auditTrail;
    private readonly IPrepaidBookingLookup? _bookingLookup;

    /// <summary>
    /// Initializes a new instance of <see cref="OverstayRelocationProcessor"/>.
    /// </summary>
    /// <param name="sessionRepository">Parking session repository.</param>
    /// <param name="violationRepository">Slot violation repository.</param>
    /// <param name="parkingLotGateway">Parking lot gRPC gateway for penalty slot assignment and staff queries.</param>
    /// <param name="notificationSender">Best-effort notification sender.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Diagnostic logger.</param>
    /// <param name="timeProvider">Optional clock override; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Optional monitor configuration options.</param>
    /// <param name="auditTrail">Optional audit trail.</param>
    public OverstayRelocationProcessor(
        IParkingSessionRepository sessionRepository,
        ISlotViolationRepository violationRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        INotificationSender notificationSender,
        IUnitOfWork unitOfWork,
        ILogger<OverstayRelocationProcessor> logger,
        TimeProvider? timeProvider = null,
        OverstayMonitorOptions? options = null,
        IAuditTrail? auditTrail = null,
        IPrepaidBookingLookup? bookingLookup = null)
    {
        _sessionRepository = sessionRepository;
        _violationRepository = violationRepository;
        _parkingLotGateway = parkingLotGateway;
        _notificationSender = notificationSender;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new OverstayMonitorOptions();
        _auditTrail = auditTrail;
        _bookingLookup = bookingLookup;
    }

    /// <summary>
    /// Scans active sessions past their <see cref="ParkingSession.BookedEndTimeUtc"/> without an active/relocated
    /// violation, holds a penalty slot, persists an overstay relocation order, and dispatches alerts.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of overstay relocation orders created during this sweep.</returns>
    public async Task<int> ProcessAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return 0;
        }

        var nowUtc = _time.GetUtcNow().UtcDateTime;
        var candidates = await _sessionRepository.GetOverstaySessionsWithoutRelocationAsync(nowUtc, cancellationToken);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var lotNameCache = new Dictionary<Guid, string?>();
        var staffIdsCache = new Dictionary<Guid, IReadOnlyList<Guid>>();
        var createdCount = 0;

        foreach (var session in candidates)
        {
            try
            {
                if (session.Status != ParkingSessionStatus.Active ||
                    session.BookedEndTimeUtc is not { } bookedEnd ||
                    bookedEnd > nowUtc)
                {
                    continue;
                }

                // Re-check inside the loop so concurrent sweeps or manual reports never create duplicate orders.
                if (await _violationRepository.HasActiveOrRelocatedViolationAsync(session.Id, cancellationToken))
                {
                    continue;
                }

                if (!await IsStillOverstayingAsync(session, bookedEnd, nowUtc, cancellationToken))
                {
                    continue;
                }

                var assignResult = await _parkingLotGateway.AssignPenaltySlotAsync(
                    session.ParkingLotId,
                    session.SlotCode,
                    session.EntryLicensePlate,
                    cancellationToken);

                var lotName = await GetLotNameAsync(session.ParkingLotId, lotNameCache, cancellationToken);
                var staffUserIds = await GetStaffUserIdsAsync(session.ParkingLotId, staffIdsCache, cancellationToken);

                if (!assignResult.Success ||
                    assignResult.TargetPenaltySlotId is not { } targetPenaltySlotId ||
                    string.IsNullOrWhiteSpace(assignResult.TargetPenaltySlotCode))
                {
                    _logger.LogWarning(
                        "Penalty zone full or unavailable for overstay Session={SessionId} Lot={LotId} Slot={SlotCode}: {Message}",
                        session.Id, session.ParkingLotId, session.SlotCode, assignResult.Message);

                    foreach (var userId in staffUserIds)
                    {
                        await _notificationSender.SendAsync(
                            SessionNotifications.StaffPenaltyZoneFull(userId, session, lotName, nowUtc),
                            cancellationToken);
                    }

                    continue;
                }

                var record = SlotViolationRecord.CreateOverstayPending(
                    session,
                    targetPenaltySlotId,
                    assignResult.TargetPenaltySlotCode,
                    nowUtc);

                try
                {
                    await _violationRepository.AddAsync(record, cancellationToken);
                    _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.SessionWrongSlotReport, nameof(SlotViolationRecord), record.Id.ToString())
                    {
                        LotId = session.ParkingLotId,
                        Reason = "OverstayRelocationCreated",
                        After = new
                        {
                            violationId = record.Id,
                            sessionId = session.Id,
                            type = record.Type.ToString(),
                            plate = PiiMask.Plate(session.EntryLicensePlate),
                            originalSlotCode = record.OriginalSlotCode,
                            targetPenaltySlotCode = record.TargetPenaltySlotCode
                        }
                    });
                    await _unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch
                {
                    // Compensation: release the held penalty slot in Parking if persistence fails.
                    await _parkingLotGateway.ReleasePenaltyHoldAsync(
                        session.ParkingLotId,
                        targetPenaltySlotId,
                        CancellationToken.None);
                    throw;
                }

                createdCount++;

                foreach (var userId in staffUserIds)
                {
                    await _notificationSender.SendAsync(
                        SessionNotifications.StaffOverstayRelocationCreated(userId, record, session, lotName),
                        cancellationToken);
                }

                if (SessionNotifications.OverstayRelocationCreated(session, bookedEnd, record.Id) is { } driverNotice)
                {
                    await _notificationSender.SendAsync(driverNotice, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "OverstayRelocationProcessor failed for Session={SessionId}; will retry on next sweep.",
                    session.Id);
            }
        }

        if (createdCount > 0)
        {
            _logger.LogInformation("OverstayRelocationProcessor created {Count} overstay relocation order(s).", createdCount);
        }

        return createdCount;
    }

    /// <summary>
    /// Asks Booking for the reservation's current end before relocating: the end-time push from an extension is
    /// best effort, so a missed push must not relocate and double-charge a driver who already extended.
    /// </summary>
    /// <returns>False when the booking now ends later (session end synced) or Booking cannot be reached.</returns>
    private async Task<bool> IsStillOverstayingAsync(
        ParkingSession session,
        DateTime bookedEnd,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (_bookingLookup == null || session.ReservationId is not { } reservationId || reservationId == Guid.Empty)
        {
            return true;
        }

        var current = await _bookingLookup.LookupByReservationIdAsync(reservationId, cancellationToken);
        if (current?.Status == PrepaidLookupStatus.ServiceUnavailable)
        {
            _logger.LogWarning(
                "Booking unreachable while checking overstay Session={SessionId}; relocation postponed to the next sweep.",
                session.Id);
            return false;
        }

        if (current?.Booking?.EndTimeUtc is not { } latestEnd || latestEnd <= bookedEnd)
        {
            return true;
        }

        var tracked = await _sessionRepository.GetActiveByReservationIdAsync(reservationId, cancellationToken);
        if (tracked != null && tracked.BookedEndTimeUtc is { } trackedEnd && latestEnd > trackedEnd)
        {
            tracked.ExtendBookedEnd(latestEnd);
            await _sessionRepository.UpdateAsync(tracked, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Synced missed booking extension for Session={SessionId}: booked end {OldEnd:o} -> {NewEnd:o}.",
                session.Id, bookedEnd, latestEnd);
        }

        return latestEnd <= nowUtc;
    }

    private async Task<string?> GetLotNameAsync(
        Guid lotId,
        IDictionary<Guid, string?> cache,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(lotId, out var cached))
        {
            return cached;
        }

        var name = await _parkingLotGateway.GetParkingLotNameAsync(lotId, cancellationToken);
        cache[lotId] = name;
        return name;
    }

    private async Task<IReadOnlyList<Guid>> GetStaffUserIdsAsync(
        Guid lotId,
        IDictionary<Guid, IReadOnlyList<Guid>> cache,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(lotId, out var cached))
        {
            return cached;
        }

        var ids = await _parkingLotGateway.ListLotStaffUserIdsAsync(lotId, cancellationToken);
        cache[lotId] = ids;
        return ids;
    }
}
