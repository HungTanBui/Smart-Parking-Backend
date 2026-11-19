using System.Globalization;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// One person's side of a schedule change: the shifts they take and the ones they give away.
/// </summary>
/// <param name="StaffUserId">The person.</param>
/// <param name="Who">How the message names them ("Bạn", a full name), or null when the caller only edits one person.</param>
/// <param name="Taking">Shifts that become theirs (new or moved to them).</param>
/// <param name="GivingAway">Ids of their shifts that leave them in the same change.</param>
public sealed record ScheduleChange(Guid StaffUserId, string? Who, IReadOnlyList<ShiftAssignment> Taking, IReadOnlyCollection<Guid> GivingAway);

/// <summary>
/// Refuses schedule changes that break the labour code's rest between shifts (art. 109) or weekly hours (art. 105),
/// for manager assignments and shift swaps alike.
/// </summary>
public static class ScheduleGuard
{
    /// <summary>
    /// Loads each person's neighbouring shifts and throws when a change leaves them less than 12 hours of rest
    /// between two shifts or more than 48 normal hours in a week.
    /// </summary>
    /// <param name="assignments">The shift-assignment repository.</param>
    /// <param name="changes">The people the change touches.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every change is allowed.</returns>
    /// <exception cref="BusinessRuleException">A change breaks a rule (400, SHIFT_REST_TOO_SHORT or SHIFT_WEEK_TOO_LONG).</exception>
    public static async Task EnsureAllowedAsync(
        IShiftAssignmentRepository assignments,
        IReadOnlyList<ScheduleChange> changes,
        CancellationToken cancellationToken)
    {
        var problems = new List<(ScheduleChange Change, ScheduleWarning Problem)>();
        foreach (var change in changes.Where(c => c.Taking.Count > 0))
        {
            var (from, to) = ScheduleRules.ChangeWindow(change.Taking);
            var takenIds = change.Taking.Select(t => t.Id).ToHashSet();
            var current = await assignments.GetByStaffAndDateRangeAsync(change.StaffUserId, from, to, cancellationToken);
            var schedule = current
                .Where(s => !change.GivingAway.Contains(s.Id) && !takenIds.Contains(s.Id))
                .Concat(change.Taking);
            problems.AddRange(ScheduleRules.CheckChange(change.StaffUserId, schedule, takenIds).Select(p => (change, p)));
        }

        if (problems.Count == 0)
        {
            return;
        }

        var code = problems[0].Problem.Kind == ScheduleWarningKind.OverWeeklyHours
            ? ShiftMessages.ShiftWeekTooLongCode
            : ShiftMessages.ShiftRestTooShortCode;
        throw new BusinessRuleException(string.Join(" ", problems.Select(p => Describe(p.Change.Who, p.Problem))), code);
    }

    /// <summary>
    /// The Vietnamese sentence for one problem.
    /// </summary>
    /// <param name="who">How to name the person, or null.</param>
    /// <param name="problem">The problem.</param>
    /// <returns>The sentence.</returns>
    public static string Describe(string? who, ScheduleWarning problem)
    {
        var date = problem.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var subject = string.IsNullOrWhiteSpace(who) ? string.Empty : $"{who}: ";
        return problem.Kind == ScheduleWarningKind.OverWeeklyHours
            ? $"{subject}tuần từ {date} sẽ có {problem.Hours} giờ làm, vượt 48 giờ/tuần (Điều 105 Bộ luật Lao động). Giờ vượt cần đăng ký làm thêm giờ."
            : $"{subject}chỉ nghỉ {problem.Hours} giờ trước ca ngày {date}, luật yêu cầu ít nhất 12 giờ giữa hai ca (Điều 109 Bộ luật Lao động).";
    }
}
