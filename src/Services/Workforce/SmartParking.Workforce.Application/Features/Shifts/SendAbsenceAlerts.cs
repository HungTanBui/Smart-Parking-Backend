using System.Globalization;
using MediatR;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Configuration for periodic absence detection alerts (<c>Workforce:AbsenceAlert</c>).
/// </summary>
public sealed class AbsenceAlertOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Workforce:AbsenceAlert";

    /// <summary>Polling interval in seconds (default 60).</summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>Minutes after shift start before an unclocked-in assignment triggers an alert (default 15).</summary>
    public int GraceMinutes { get; set; } = 15;
}

/// <summary>
/// Checks recently started shift assignments without clock-in and notifies each lot's manager.
/// </summary>
/// <param name="Now">The current server timestamp.</param>
/// <param name="GraceMinutes">Minutes after shift start before alerting (default 15).</param>
public sealed record SendAbsenceAlertsCommand(DateTimeOffset Now, int GraceMinutes = 15) : IRequest<int>;

/// <summary>
/// Handles <see cref="SendAbsenceAlertsCommand"/>.
/// </summary>
public sealed class SendAbsenceAlertsHandler : IRequestHandler<SendAbsenceAlertsCommand, int>
{
    private static readonly TimeSpan LookbackWindow = TimeSpan.FromHours(2);

    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IParkingLotGateway _lots;
    private readonly IStaffDirectory _staffDirectory;
    private readonly INotificationSender _notifications;

    /// <summary>
    /// Initializes a new instance of the <see cref="SendAbsenceAlertsHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="lots">The parking lot gateway.</param>
    /// <param name="staffDirectory">The Identity staff directory.</param>
    /// <param name="notifications">The notification sender.</param>
    public SendAbsenceAlertsHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IParkingLotGateway lots,
        IStaffDirectory staffDirectory,
        INotificationSender notifications)
    {
        _assignments = assignments;
        _attendances = attendances;
        _lots = lots;
        _staffDirectory = staffDirectory;
        _notifications = notifications;
    }

    /// <summary>
    /// Finds still-running assignments whose <c>StartsAt + grace</c> fell within the last 2 hours without a clock-in and alerts each lot manager.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of absence alert notifications sent.</returns>
    public async Task<int> Handle(SendAbsenceAlertsCommand request, CancellationToken cancellationToken)
    {
        var grace = TimeSpan.FromMinutes(request.GraceMinutes > 0 ? request.GraceMinutes : 15);
        var to = request.Now - grace;
        var from = to - LookbackWindow;

        var candidates = (await _assignments.GetStartedInWindowAsync(from, to, cancellationToken))
            .Where(a => a.StartsAt + grace <= request.Now && a.StartsAt + grace > request.Now - LookbackWindow && a.EndsAt > request.Now)
            .ToList();
        if (candidates.Count == 0)
        {
            return 0;
        }

        var clockedInIds = (await _attendances.GetByAssignmentIdsAsync(
                candidates.Select(a => a.Id).ToList(),
                cancellationToken))
            .Where(a => a.ClockInAt != null)
            .Select(a => a.ShiftAssignmentId)
            .ToHashSet();

        var missing = candidates.Where(a => !clockedInIds.Contains(a.Id)).ToList();
        if (missing.Count == 0)
        {
            return 0;
        }

        var staffIds = missing.Select(a => a.StaffUserId).Distinct().ToList();
        var directory = await _staffDirectory.GetByIdsAsync(staffIds, cancellationToken);
        var lotCache = new Dictionary<Guid, LotInfo?>();
        var sentCount = 0;

        foreach (var assignment in missing)
        {
            if (!lotCache.TryGetValue(assignment.ParkingLotId, out var lot))
            {
                lot = await _lots.GetSummaryAsync(assignment.ParkingLotId, cancellationToken);
                lotCache[assignment.ParkingLotId] = lot;
            }

            if (lot?.ManagerId is not { } managerId || managerId == Guid.Empty)
            {
                continue;
            }

            var staffName = directory.Found.TryGetValue(assignment.StaffUserId, out var info) &&
                            !string.IsNullOrWhiteSpace(info.FullName)
                ? info.FullName
                : "Nhân viên";
            var shiftName = assignment.Shift?.Name ?? string.Empty;
            var startLocal = assignment.StartsAt.ToOffset(ShiftClock.VietnamOffset).ToString("HH:mm", CultureInfo.InvariantCulture);
            var lateMinutes = Math.Max(1, (int)(request.Now - assignment.StartsAt).TotalMinutes);

            await _notifications.SendAsync(
                new NotificationMessage(
                    managerId,
                    "Shift",
                    "Nhân viên chưa chấm công vào ca",
                    $"{staffName} chưa chấm công ca {shiftName} ({startLocal}) hôm nay, đã trễ {lateMinutes} phút.",
                    "/manager/shifts",
                    assignment.Id.ToString(),
                    $"workforce-absent-{assignment.Id}",
                    SendEmail: false),
                cancellationToken);
            sentCount++;
        }

        return sentCount;
    }
}
