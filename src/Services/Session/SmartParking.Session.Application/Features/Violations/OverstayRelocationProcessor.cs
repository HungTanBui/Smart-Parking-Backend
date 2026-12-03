using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.Application.Features.Violations;

/// <summary>
/// Sweeps active sessions past their booked end time and syncs missed booking extensions
/// while keeping vehicles on their actual parking slots without penalty relocation.
/// </summary>
public sealed class OverstayRelocationProcessor
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<OverstayRelocationProcessor> _logger;
    private readonly TimeProvider _time;
    private readonly OverstayMonitorOptions _options;
    private readonly IPrepaidBookingLookup? _bookingLookup;

    /// <summary>
    /// Initializes a new instance of <see cref="OverstayRelocationProcessor"/>.
    /// </summary>
    /// <param name="sessionRepository">Parking session repository.</param>
    /// <param name="violationRepository">Legacy slot violation repository parameter retained for DI compatibility.</param>
    /// <param name="parkingLotGateway">Legacy Parking lot gRPC gateway parameter retained for DI compatibility.</param>
    /// <param name="notificationSender">Legacy notification sender parameter retained for DI compatibility.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Diagnostic logger.</param>
    /// <param name="timeProvider">Optional clock override; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Optional monitor configuration options.</param>
    /// <param name="auditTrail">Optional audit trail.</param>
    /// <param name="bookingLookup">Optional booking lookup for extension sync.</param>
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
        _ = violationRepository;
        _ = parkingLotGateway;
        _ = notificationSender;
        _ = auditTrail;
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new OverstayMonitorOptions();
        _bookingLookup = bookingLookup;
    }

    /// <summary>
    /// Syncs missed booking extensions for overstaying active sessions while leaving each vehicle
    /// on its actual slot without assigning penalty slots or creating relocation orders.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Always <c>0</c>, as overstay relocation to penalty zones is disabled.</returns>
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

                await IsStillOverstayingAsync(session, bookedEnd, nowUtc, cancellationToken);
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

        return 0;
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
}
