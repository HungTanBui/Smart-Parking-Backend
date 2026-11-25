using System.Globalization;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// A lot staff member considered as a replacement for an assignment or open vacancy.
/// </summary>
/// <param name="StaffUserId">The staff user identifier.</param>
/// <param name="FullName">The staff member's full name from Identity, if known.</param>
/// <param name="Available">True when the person can take the shift without rule conflicts.</param>
/// <param name="Reason">Vietnamese explanation when <paramref name="Available"/> is false; otherwise null.</param>
public sealed record ReplacementCandidateDto(
    Guid StaffUserId,
    string? FullName,
    bool Available,
    string? Reason);

/// <summary>
/// Shared candidate evaluation, eligibility enforcement, and notification helpers for shift replacements and vacancies.
/// </summary>
internal static class ShiftReplacementSupport
{
    /// <summary>
    /// Evaluates every active staff member of a lot (excluding one person) against a target shift window.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="excludedStaffUserId">The current or former staff user to exclude.</param>
    /// <param name="probe">A shift assignment representing the target time window and break duration.</param>
    /// <param name="lots">The Parking lot gateway.</param>
    /// <param name="staffDirectory">The Identity staff directory.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="requests">The staff request repository.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Candidates ordered with available staff first, then alphabetically by name.</returns>
    public static async Task<IReadOnlyList<ReplacementCandidateDto>> EvaluateCandidatesAsync(
        Guid lotId,
        Guid excludedStaffUserId,
        ShiftAssignment probe,
        IParkingLotGateway lots,
        IStaffDirectory staffDirectory,
        IShiftAssignmentRepository assignments,
        IStaffRequestRepository requests,
        CancellationToken ct)
    {
        var activeStaff = await lots.GetActiveAssignmentsByLotIdAsync(lotId, ct);
        var candidateIds = activeStaff
            .Select(x => x.StaffUserId)
            .Where(id => id != excludedStaffUserId)
            .Distinct()
            .ToList();

        if (candidateIds.Count == 0)
        {
            return [];
        }

        var directory = await staffDirectory.GetByIdsAsync(candidateIds, ct);
        var names = directory.Found;
        var (from, to) = ScheduleRules.ChangeWindow([probe]);
        var takenIds = new HashSet<Guid> { probe.Id };
        var candidates = new List<ReplacementCandidateDto>(candidateIds.Count);

        foreach (var staffId in candidateIds)
        {
            var fullName = names.TryGetValue(staffId, out var info) ? info.FullName : null;
            var reason = await CheckCandidateUnavailableReasonAsync(
                staffId, probe, from, to, takenIds, assignments, requests, ct);
            candidates.Add(new ReplacementCandidateDto(staffId, fullName, reason == null, reason));
        }

        return candidates
            .OrderByDescending(c => c.Available)
            .ThenBy(c => c.FullName == null)
            .ThenBy(c => c.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.StaffUserId)
            .ToList();
    }

    /// <summary>
    /// Verifies that a staff member is active on the lot and eligible to take the target shift.
    /// </summary>
    /// <param name="newStaffUserId">The incoming staff member identifier.</param>
    /// <param name="taking">The shift assignment being taken.</param>
    /// <param name="activeLotStaffIds">Active staff user identifiers at the lot.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="requests">The staff request repository.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the candidate is eligible.</returns>
    /// <exception cref="BusinessRuleException">The candidate is not on the lot, overlaps another shift, is on leave, or breaks rest/weekly-hour rules.</exception>
    public static async Task EnsureCandidateEligibleAsync(
        Guid newStaffUserId,
        ShiftAssignment taking,
        IReadOnlySet<Guid> activeLotStaffIds,
        IShiftAssignmentRepository assignments,
        IStaffRequestRepository requests,
        CancellationToken ct)
    {
        if (!activeLotStaffIds.Contains(newStaffUserId))
        {
            throw new BusinessRuleException(ShiftMessages.StaffNotOnLot, ShiftMessages.StaffNotOnLotCode);
        }

        var overlaps = await assignments.GetByStaffAndTimeRangeAsync(
            newStaffUserId, taking.StartsAt, taking.EndsAt, ct);
        if (overlaps.Any(x => x.Id != taking.Id))
        {
            throw new BusinessRuleException(ShiftMessages.ShiftOverlap, ShiftMessages.ShiftOverlapCode);
        }

        var leaves = await requests.GetOpenLeaveOverlappingAsync(
            newStaffUserId, taking.WorkDate, taking.WorkDate, ct);
        if (leaves.Count > 0)
        {
            throw new BusinessRuleException(ShiftMessages.ReplacementOnLeave, ShiftMessages.ReplacementOnLeaveCode);
        }

        await ScheduleGuard.EnsureAllowedAsync(
            assignments,
            [new ScheduleChange(newStaffUserId, Who: null, [taking], GivingAway: [])],
            ct);
    }

    /// <summary>
    /// Formats a date as <c>dd/MM</c> for Vietnamese shift notifications.
    /// </summary>
    /// <param name="date">The work date.</param>
    /// <returns>The formatted short date.</returns>
    public static string FormatShortDate(DateOnly date) =>
        date.ToString("dd/MM", CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats a shift start and end window in Vietnam local time (<c>HH:mm-HH:mm</c>).
    /// </summary>
    /// <param name="startsAt">The shift start timestamp.</param>
    /// <param name="endsAt">The shift end timestamp.</param>
    /// <returns>The formatted local time range.</returns>
    public static string FormatVietnamTimeRange(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        var startLocal = startsAt.ToOffset(ShiftClock.VietnamOffset);
        var endLocal = endsAt.ToOffset(ShiftClock.VietnamOffset);
        return string.Create(CultureInfo.InvariantCulture, $"{startLocal:HH:mm}-{endLocal:HH:mm}");
    }

    /// <summary>
    /// Sends a best-effort shift-assignment notification to the incoming replacement staff member.
    /// </summary>
    /// <param name="notifications">The notification sender.</param>
    /// <param name="newStaffUserId">The recipient staff user identifier.</param>
    /// <param name="assignmentId">The assigned shift identifier.</param>
    /// <param name="shiftName">The shift name.</param>
    /// <param name="workDate">The shift work date.</param>
    /// <param name="startsAt">The shift start timestamp.</param>
    /// <param name="endsAt">The shift end timestamp.</param>
    /// <param name="dedupKey">The unique deduplication key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the send operation.</returns>
    public static Task NotifyAssignedReplacementAsync(
        INotificationSender notifications,
        Guid newStaffUserId,
        Guid assignmentId,
        string shiftName,
        DateOnly workDate,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string dedupKey,
        CancellationToken ct) =>
        notifications.SendAsync(
            new NotificationMessage(
                newStaffUserId,
                "Shift",
                "Được xếp ca thay",
                $"Bạn được xếp ca thay: {shiftName} ngày {FormatShortDate(workDate)} ({FormatVietnamTimeRange(startsAt, endsAt)})",
                "/staff/shifts",
                assignmentId.ToString(),
                dedupKey,
                SendEmail: false),
            ct);

    /// <summary>
    /// Returns the first Vietnamese reason a candidate cannot take <paramref name="probe"/>, or null when eligible.
    /// </summary>
    private static async Task<string?> CheckCandidateUnavailableReasonAsync(
        Guid staffUserId,
        ShiftAssignment probe,
        DateOnly from,
        DateOnly to,
        IReadOnlySet<Guid> takenIds,
        IShiftAssignmentRepository assignments,
        IStaffRequestRepository requests,
        CancellationToken ct)
    {
        var overlaps = await assignments.GetByStaffAndTimeRangeAsync(
            staffUserId, probe.StartsAt, probe.EndsAt, ct);
        if (overlaps.Any(x => x.Id != probe.Id))
        {
            return ShiftMessages.ShiftOverlap;
        }

        var leaves = await requests.GetOpenLeaveOverlappingAsync(
            staffUserId, probe.WorkDate, probe.WorkDate, ct);
        if (leaves.Count > 0)
        {
            return ShiftMessages.ReplacementOnLeave;
        }

        var current = await assignments.GetByStaffAndDateRangeAsync(staffUserId, from, to, ct);
        var schedule = current.Where(s => !takenIds.Contains(s.Id)).Concat([probe]);
        var problems = ScheduleRules.CheckChange(staffUserId, schedule, takenIds);
        if (problems.Count > 0)
        {
            return string.Join(" ", problems.Select(p => ScheduleGuard.Describe(null, p)));
        }

        return null;
    }
}
