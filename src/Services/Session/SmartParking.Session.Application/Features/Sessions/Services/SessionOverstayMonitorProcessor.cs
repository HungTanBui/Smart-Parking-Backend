using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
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

    /// <summary>
    /// Initializes a new instance of <see cref="SessionOverstayMonitorProcessor"/>.
    /// </summary>
    /// <param name="sessionRepository">Parking session repository.</param>
    /// <param name="notifications">Best-effort notification sender.</param>
    /// <param name="logger">Diagnostic logger.</param>
    /// <param name="timeProvider">Optional clock override; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Optional monitor thresholds; defaults to <see cref="OverstayMonitorOptions"/> defaults.</param>
    public SessionOverstayMonitorProcessor(
        IParkingSessionRepository sessionRepository,
        INotificationSender notifications,
        ILogger<SessionOverstayMonitorProcessor> logger,
        TimeProvider? timeProvider = null,
        OverstayMonitorOptions? options = null)
    {
        _sessionRepository = sessionRepository;
        _notifications = notifications;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new OverstayMonitorOptions();
    }

    /// <summary>
    /// Scans active sessions with registered owners or booked end times and dispatches
    /// pre-expiry, overstay, or long-stay alerts where thresholds are crossed.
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

        var dispatchedCount = 0;

        foreach (var session in activeSessions)
        {
            NotificationMessage? alert = null;

            if (session.BookedEndTimeUtc is { } bookedEnd)
            {
                if (nowUtc >= bookedEnd.AddMinutes(_options.OverstayStage3Minutes))
                {
                    var overstayMinutes = (int)Math.Floor((nowUtc - bookedEnd).TotalMinutes);
                    alert = SessionNotifications.OverstayAlert(session, bookedEnd, overstayMinutes, stage: 3);
                }
                else if (nowUtc >= bookedEnd.AddMinutes(_options.OverstayStage2Minutes))
                {
                    var overstayMinutes = (int)Math.Floor((nowUtc - bookedEnd).TotalMinutes);
                    alert = SessionNotifications.OverstayAlert(session, bookedEnd, overstayMinutes, stage: 2);
                }
                else if (nowUtc >= bookedEnd.AddMinutes(_options.OverstayStage1Minutes))
                {
                    var overstayMinutes = (int)Math.Floor((nowUtc - bookedEnd).TotalMinutes);
                    alert = SessionNotifications.OverstayAlert(session, bookedEnd, overstayMinutes, stage: 1);
                }
                else if (nowUtc < bookedEnd && (bookedEnd - nowUtc) <= TimeSpan.FromMinutes(_options.PreExpiryWarningMinutes))
                {
                    alert = SessionNotifications.ExpiringSoon(session, bookedEnd);
                }
            }
            else if (session.OwnerUserId != null &&
                     (nowUtc - session.EntryTimeUtc) >= TimeSpan.FromHours(_options.WalkInLongStayHours))
            {
                var parkedHours = (int)Math.Floor((nowUtc - session.EntryTimeUtc).TotalHours);
                alert = SessionNotifications.LongStayAlert(session, parkedHours);
            }

            if (alert != null)
            {
                await _notifications.SendAsync(alert, cancellationToken);
                dispatchedCount++;
            }
        }

        if (dispatchedCount > 0)
        {
            _logger.LogInformation("SessionOverstayMonitorProcessor dispatched {Count} session alert(s).", dispatchedCount);
        }

        return dispatchedCount;
    }
}
