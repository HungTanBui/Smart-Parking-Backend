using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Services;

/// <summary>Kind of working-time rule a schedule breaks.</summary>
public enum ScheduleWarningKind
{
    /// <summary>Less than 12 hours between two shifts (labour code art. 109).</summary>
    ShortRestBetweenShifts = 0,

    /// <summary>No 24 consecutive hours off in a week (labour code art. 111).</summary>
    NoWeeklyRest = 1,

    /// <summary>More than 48 scheduled hours in a week (labour code art. 105).</summary>
    OverWeeklyHours = 2
}

/// <summary>A working-time rule a person's schedule breaks.</summary>
/// <param name="StaffUserId">The person.</param>
/// <param name="Kind">The rule.</param>
/// <param name="Date">The work date the problem starts on (the Monday for weekly rules).</param>
/// <param name="Hours">Rest hours (between shifts, longest in the week) or scheduled hours of the week.</param>
public sealed record ScheduleWarning(Guid StaffUserId, ScheduleWarningKind Kind, DateOnly Date, decimal Hours);

/// <summary>
/// Checks a schedule against the working-time rules of the labour code.
/// <see cref="Check"/> lists every problem of a schedule (shown as warnings, also for schedules made before the rules
/// were enforced). <see cref="CheckChange"/> finds the problems a new or moved shift would cause; those are refused,
/// because the law allows no exception for the 12-hour rest between shifts (art. 109) or the 48 normal hours a week
/// (art. 105, more hours go through overtime). The 24-hour weekly rest stays a warning: art. 111 lets a work cycle
/// average four rest days a month instead.
/// </summary>
public static class ScheduleRules
{
    private static readonly TimeSpan MinRestBetweenShifts = TimeSpan.FromHours(12);
    private static readonly TimeSpan MinWeeklyRest = TimeSpan.FromHours(24);
    private const int MaxWeeklyMinutes = 48 * 60;

    /// <summary>
    /// Work dates to load around the shifts a person takes so <see cref="CheckChange"/> sees every neighbour:
    /// the day before the first week (a night shift ending that morning) to the Monday after the last week.
    /// </summary>
    /// <param name="taking">The shifts the person takes (at least one).</param>
    /// <returns>The first and last work date to load.</returns>
    /// <exception cref="ArgumentException">No shift is given.</exception>
    public static (DateOnly From, DateOnly To) ChangeWindow(IReadOnlyCollection<ShiftAssignment> taking)
    {
        if (taking.Count == 0)
        {
            throw new ArgumentException("At least one shift is needed.", nameof(taking));
        }

        return (Monday(taking.Min(s => s.WorkDate)).AddDays(-1), Monday(taking.Max(s => s.WorkDate)).AddDays(7));
    }

    /// <summary>
    /// The rest and weekly-hours problems one person's schedule would have because of some shifts it takes.
    /// Only problems touching a taken shift count, so an old problem elsewhere does not block a fix.
    /// Overlapping shifts are not a rest problem: callers refuse them with their own overlap check.
    /// </summary>
    /// <param name="staffUserId">The person (all <paramref name="schedule"/> is treated as theirs).</param>
    /// <param name="schedule">The person's shifts after the change: kept ones plus the taken ones.</param>
    /// <param name="takenIds">Ids of the taken shifts inside <paramref name="schedule"/>.</param>
    /// <returns>The problems, by date; empty when the change is allowed.</returns>
    public static IReadOnlyList<ScheduleWarning> CheckChange(
        Guid staffUserId, IEnumerable<ShiftAssignment> schedule, IReadOnlySet<Guid> takenIds)
    {
        var ordered = schedule.OrderBy(s => s.StartsAt).ToList();
        var problems = new List<ScheduleWarning>();
        for (var i = 1; i < ordered.Count; i++)
        {
            var rest = ordered[i].StartsAt - ordered[i - 1].EndsAt;
            if (rest >= TimeSpan.Zero && rest < MinRestBetweenShifts &&
                (takenIds.Contains(ordered[i].Id) || takenIds.Contains(ordered[i - 1].Id)))
            {
                problems.Add(new ScheduleWarning(staffUserId, ScheduleWarningKind.ShortRestBetweenShifts, ordered[i].WorkDate, Hours(rest)));
            }
        }

        foreach (var week in ordered.GroupBy(s => Monday(s.WorkDate)).Where(w => w.Any(s => takenIds.Contains(s.Id))))
        {
            var minutes = week.Sum(s => ShiftClock.PaidWorkedMinutes(s, s.StartsAt, s.EndsAt));
            if (minutes > MaxWeeklyMinutes)
            {
                problems.Add(new ScheduleWarning(staffUserId, ScheduleWarningKind.OverWeeklyHours, week.Key, Math.Round(minutes / 60m, 1)));
            }
        }

        return problems.OrderBy(p => p.Date).ThenBy(p => p.Kind).ToList();
    }

    /// <summary>
    /// Finds the warnings of a schedule.
    /// </summary>
    /// <param name="shifts">The shifts of the range (any people).</param>
    /// <param name="from">First work date shown.</param>
    /// <param name="to">Last work date shown (weekly rest is only checked for weeks fully inside the range).</param>
    /// <returns>The warnings by person and date.</returns>
    public static IReadOnlyList<ScheduleWarning> Check(IEnumerable<ShiftAssignment> shifts, DateOnly from, DateOnly to)
    {
        var warnings = new List<ScheduleWarning>();
        foreach (var person in shifts.GroupBy(s => s.StaffUserId))
        {
            var ordered = person.OrderBy(s => s.StartsAt).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                var rest = ordered[i].StartsAt - ordered[i - 1].EndsAt;
                if (rest < MinRestBetweenShifts)
                {
                    warnings.Add(new ScheduleWarning(person.Key, ScheduleWarningKind.ShortRestBetweenShifts, ordered[i].WorkDate, Hours(rest)));
                }
            }

            foreach (var week in ordered.GroupBy(s => Monday(s.WorkDate)))
            {
                var minutes = week.Sum(s => ShiftClock.PaidWorkedMinutes(s, s.StartsAt, s.EndsAt));
                if (minutes > MaxWeeklyMinutes)
                {
                    warnings.Add(new ScheduleWarning(person.Key, ScheduleWarningKind.OverWeeklyHours, week.Key, Math.Round(minutes / 60m, 1)));
                }

                if (week.Key >= from && week.Key.AddDays(6) <= to)
                {
                    var longest = LongestRest(week.Key, ordered);
                    if (longest < MinWeeklyRest)
                    {
                        warnings.Add(new ScheduleWarning(person.Key, ScheduleWarningKind.NoWeeklyRest, week.Key, Hours(longest)));
                    }
                }
            }
        }

        return warnings.OrderBy(w => w.Date).ThenBy(w => w.Kind).ToList();
    }

    /// <summary>
    /// The longest time off inside a Monday–Sunday week (Vietnam time), counting shifts that spill into it.
    /// </summary>
    /// <param name="monday">The week's Monday.</param>
    /// <param name="shifts">The person's shifts, by start.</param>
    /// <returns>The longest rest.</returns>
    private static TimeSpan LongestRest(DateOnly monday, IReadOnlyList<ShiftAssignment> shifts)
    {
        var weekStart = new DateTimeOffset(monday.ToDateTime(TimeOnly.MinValue), ShiftClock.VietnamOffset);
        var weekEnd = weekStart.AddDays(7);
        var cursor = weekStart;
        var longest = TimeSpan.Zero;
        foreach (var s in shifts.Where(s => s.EndsAt > weekStart && s.StartsAt < weekEnd))
        {
            if (s.StartsAt - cursor > longest)
            {
                longest = s.StartsAt - cursor;
            }

            if (s.EndsAt > cursor)
            {
                cursor = s.EndsAt;
            }
        }

        return weekEnd - cursor > longest ? weekEnd - cursor : longest;
    }

    /// <summary>
    /// The Monday of a date's week.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>The Monday.</returns>
    private static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>
    /// A duration in hours, one decimal.
    /// </summary>
    /// <param name="span">The duration.</param>
    /// <returns>The hours.</returns>
    private static decimal Hours(TimeSpan span) => Math.Round((decimal)span.TotalHours, 1);
}
