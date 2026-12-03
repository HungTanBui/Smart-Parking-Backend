using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Services;

/// <summary>
/// Evaluates active parking sessions for pre-expiry reminders, reservation overstays,
/// and extended walk-in stays, dispatching deduplicated notifications.
/// </summary>
public sealed class SessionOverstayMonitorProcessor
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly INotificationSender _notifications;
    private readonly ILogger<SessionOverstayMonitorProcessor> _logger;
    private readonly TimeProvider _time;
    private readonly OverstayMonitorOptions _options;
    private readonly IParkingLotGrpcGateway? _parkingLots;

    /// <summary>
    /// Initializes a new instance of <see cref="SessionOverstayMonitorProcessor"/>.
    /// </summary>
    /// <param name="sessionRepository">Parking session repository.</param>
    /// <param name="notifications">Best-effort notification sender.</param>
    /// <param name="logger">Diagnostic logger.</param>
    /// <param name="timeProvider">Optional clock override; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Optional monitor thresholds; defaults to <see cref="OverstayMonitorOptions"/> defaults.</param>
    /// <param name="parkingLots">Optional Parking Service gateway used to resolve lot display names.</param>
    public SessionOverstayMonitorProcessor(
        IParkingSessionRepository sessionRepository,
        INotificationSender notifications,
        ILogger<SessionOverstayMonitorProcessor> logger,
        TimeProvider? timeProvider = null,
        OverstayMonitorOptions? options = null,
        IParkingLotGrpcGateway? parkingLots = null)
    {
        _sessionRepository = sessionRepository;
        _notifications = notifications;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new OverstayMonitorOptions();
        _parkingLots = parkingLots;
    }

    /// <summary>
    /// Scans active sessions with registered owners or booked end times and dispatches
    /// pre-expiry, overstay, or long-stay alerts where thresholds are crossed.
    /// Pre-expiry reminders claim an atomic milestone lock so concurrent check-out, extension,
    /// or worker sweeps cannot duplicate or send stale reminders.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of notifications dispatched during this sweep.</returns>
    public async Task<int> ProcessAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return 0;
        }

        var nowUtc = _time.GetUtcNow().UtcDateTime;
        var activeSessions = await _sessionRepository.GetActiveSessionsWithOwnerAsync(cancellationToken);
        if (activeSessions.Count == 0)
        {
            return 0;
        }

        var warningMinutes = _options.PreExpiryWarningMinutes > 0 ? _options.PreExpiryWarningMinutes : 15;
        var lotNamesCache = new Dictionary<Guid, string?>();
        var dispatchedCount = 0;

        foreach (var session in activeSessions)
        {
            if (session.Status != ParkingSessionStatus.Active)
            {
                continue;
            }

            if (session.BookedEndTimeUtc is { } rawBookedEnd)
            {
                var bookedEnd = DateTime.SpecifyKind(rawBookedEnd, DateTimeKind.Utc);
                NotificationMessage? nonPreExpiryAlert = null;

                if (nowUtc >= bookedEnd.AddMinutes(_options.OverstayStage3Minutes))
                {
                    var overstayMinutes = (int)Math.Floor((nowUtc - bookedEnd).TotalMinutes);
                    nonPreExpiryAlert = SessionNotifications.OverstayAlert(session, bookedEnd, overstayMinutes, stage: 3);
                }
                else if (nowUtc >= bookedEnd.AddMinutes(_options.OverstayStage2Minutes))
                {
                    var overstayMinutes = (int)Math.Floor((nowUtc - bookedEnd).TotalMinutes);
                    nonPreExpiryAlert = SessionNotifications.OverstayAlert(session, bookedEnd, overstayMinutes, stage: 2);
                }
                else if (nowUtc >= bookedEnd.AddMinutes(_options.OverstayStage1Minutes))
                {
                    var overstayMinutes = (int)Math.Floor((nowUtc - bookedEnd).TotalMinutes);
                    nonPreExpiryAlert = SessionNotifications.OverstayAlert(session, bookedEnd, overstayMinutes, stage: 1);
                }
                else if (session.ShouldTriggerPreExpiryReminder(nowUtc, warningMinutes))
                {
                    var claimed = await _sessionRepository.TryClaimPreExpiryReminderAsync(
                        session.Id,
                        bookedEnd,
                        warningMinutes,
                        nowUtc,
                        cancellationToken);
                    if (!claimed)
                    {
                        continue;
                    }

                    var lotName = await ResolveLotNameAsync(session.ParkingLotId, lotNamesCache, cancellationToken);
                    var preExpiryAlert = SessionNotifications.ExpiringSoon(session, bookedEnd, lotName, warningMinutes);
                    if (preExpiryAlert != null)
                    {
                        var delivered = await _notifications.TrySendAsync(preExpiryAlert, cancellationToken);
                        if (delivered)
                        {
                            dispatchedCount++;
                        }
                        else
                        {
                            await _sessionRepository.ReleasePreExpiryReminderClaimAsync(
                                session.Id, bookedEnd, nowUtc, cancellationToken);
                            _logger.LogWarning(
                                "Pre-expiry reminder for SessionId={SessionId} failed to deliver; claim released for retry.",
                                session.Id);
                        }
                    }

                    continue;
                }

                if (nonPreExpiryAlert != null)
                {
                    await _notifications.SendAsync(nonPreExpiryAlert, cancellationToken);
                    dispatchedCount++;
                }
            }
            else if (session.OwnerUserId != null &&
                     (nowUtc - session.EntryTimeUtc) >= TimeSpan.FromHours(_options.WalkInLongStayHours))
            {
                var parkedHours = (int)Math.Floor((nowUtc - session.EntryTimeUtc).TotalHours);
                var longStay = SessionNotifications.LongStayAlert(session, parkedHours);
                if (longStay != null)
                {
                    await _notifications.SendAsync(longStay, cancellationToken);
                    dispatchedCount++;
                }
            }
        }

        if (dispatchedCount > 0)
        {
            _logger.LogInformation("SessionOverstayMonitorProcessor dispatched {Count} session alert(s).", dispatchedCount);
        }

        return dispatchedCount;
    }

    private async Task<string?> ResolveLotNameAsync(
        Guid parkingLotId,
        Dictionary<Guid, string?> cache,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(parkingLotId, out var cached))
        {
            return cached;
        }

        if (_parkingLots == null)
        {
            cache[parkingLotId] = null;
            return null;
        }

        try
        {
            var resolved = await _parkingLots.GetParkingLotNameAsync(parkingLotId, cancellationToken);
            cache[parkingLotId] = resolved;
            return resolved;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not resolve parking lot name for {ParkingLotId}; falling back to generic label.", parkingLotId);
            cache[parkingLotId] = null;
            return null;
        }
    }
}
