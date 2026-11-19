using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Seed;

/// <summary>
/// Demo data that shows every payroll and request feature: two locked months of attendance before the current one
/// (normal, night, late, absent, Sunday and holiday shifts, approved overtime and leave) to compute payroll from, and
/// overtime, leave and swap requests in every state around today. Runs after <see cref="DemoScheduleSeeder"/>.
/// </summary>
public static class DemoRequestsSeeder
{
    /// <summary>
    /// Seeds both demo lots (skipped for a lot that already has payroll demo data).
    /// </summary>
    /// <param name="context">The Workforce database.</param>
    /// <param name="resolveLotId">Looks up a lot id by code.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The number of shift assignments added for the history.</returns>
    public static async Task<int> SeedAsync(WorkforceDbContext context, Func<string, Task<Guid?>> resolveLotId, DateTimeOffset now)
    {
        var added = 0;
        foreach (var (code, manager, staff) in new[]
                 {
                     (DemoScheduleSeeder.UndergroundLotCode, DemoAccounts.Manager.UserId, DemoAccounts.Staff.Select(s => s.UserId).ToList()),
                     (DemoScheduleSeeder.OutdoorLotCode, DemoAccounts.OutdoorManager.UserId, DemoAccounts.OutdoorStaff.Select(s => s.UserId).ToList())
                 })
        {
            if (await resolveLotId(code) is { } lotId)
            {
                added += await SeedLotAsync(context, lotId, manager, staff, now);
            }
        }

        return added;
    }

    /// <summary>
    /// The two months before the current one, oldest first.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The first day of each month.</returns>
    public static IReadOnlyList<DateOnly> HistoryMonths(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.ToOffset(ShiftClock.VietnamOffset).DateTime);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        return [thisMonth.AddMonths(-2), thisMonth.AddMonths(-1)];
    }

    /// <summary>
    /// Seeds one lot: settings, history, locks and current requests.
    /// </summary>
    /// <param name="context">The Workforce database.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="managerId">Its manager.</param>
    /// <param name="staff">Its demo staff.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The number of history shifts added.</returns>
    private static async Task<int> SeedLotAsync(WorkforceDbContext context, Guid lotId, Guid managerId, List<Guid> staff, DateTimeOffset now)
    {
        if (await context.OvertimeRequests.AnyAsync(o => o.ParkingLotId == lotId) || staff.Count == 0)
        {
            return 0;
        }

        if (!await context.LotPayrollSettings.AnyAsync(s => s.ParkingLotId == lotId))
        {
            context.LotPayrollSettings.Add(LotPayrollSetting.Create(lotId, 1, DayOfWeek.Sunday));
        }

        var shifts = await context.Shifts.Where(s => s.ParkingLotId == lotId && s.IsActive).OrderBy(s => s.StartTime).ToListAsync();
        var position = await context.LotPositions.Where(p => p.ParkingLotId == lotId && p.IsActive).OrderBy(p => p.SortOrder).FirstOrDefaultAsync();
        if (shifts.Count == 0 || position == null)
        {
            return 0;
        }

        var holidays = (await context.PublicHolidays.Select(h => h.Date).ToListAsync()).ToHashSet();
        var busy = (await context.ShiftAssignments.Where(a => staff.Contains(a.StaffUserId)).Select(a => new { a.StaffUserId, a.WorkDate }).ToListAsync())
            .Select(x => (x.StaffUserId, x.WorkDate)).ToHashSet();
        var added = 0;
        var months = HistoryMonths(now);
        foreach (var first in months)
        {
            added += SeedMonth(context, lotId, managerId, staff, shifts, position, holidays, busy, first, first == months[^1], now);
            if (!await context.AttendancePeriodLocks.AnyAsync(l => l.ParkingLotId == lotId && l.FromDate <= first.AddMonths(1).AddDays(-1) && l.ToDate >= first))
            {
                context.AttendancePeriodLocks.Add(AttendancePeriodLock.Create(lotId, first, first.AddMonths(1).AddDays(-1), managerId, now));
            }
        }

        await context.SaveChangesAsync();
        await SeedCurrentRequestsAsync(context, lotId, managerId, staff, now);
        return added;
    }

    /// <summary>
    /// One month of history: everyone works Monday to Saturday (morning, afternoon or night by turn); the first
    /// person also works the first Sunday and the holidays; one is late now and then, one misses a day, one takes two
    /// days of annual leave in the last month, and the first and last stay 90 minutes on approved overtime.
    /// </summary>
    /// <param name="context">The Workforce database.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="managerId">The manager.</param>
    /// <param name="staff">The staff.</param>
    /// <param name="shifts">The lot's shift templates by start time.</param>
    /// <param name="position">A duty position of the lot.</param>
    /// <param name="holidays">Public holidays.</param>
    /// <param name="busy">People and days already scheduled (left alone).</param>
    /// <param name="first">The first day of the month.</param>
    /// <param name="lastMonth">Whether this is the most recent month (gets the leave).</param>
    /// <param name="now">The current time.</param>
    /// <returns>The shifts added.</returns>
    private static int SeedMonth(WorkforceDbContext context, Guid lotId, Guid managerId, List<Guid> staff, List<Shift> shifts, LotPosition position,
        HashSet<DateOnly> holidays, HashSet<(Guid, DateOnly)> busy, DateOnly first, bool lastMonth, DateTimeOffset now)
    {
        var last = first.AddMonths(1).AddDays(-1);
        var firstSunday = Enumerable.Range(0, 7).Select(first.AddDays).First(d => d.DayOfWeek == DayOfWeek.Sunday);
        var leaveFrom = Enumerable.Range(7, 7).Select(first.AddDays).First(d => d.DayOfWeek == DayOfWeek.Monday);
        var onLeave = staff.Count > 1 && lastMonth ? staff[1] : Guid.Empty;
        var added = 0;
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            for (var i = 0; i < staff.Count; i++)
            {
                var person = staff[i];
                var special = day == firstSunday || holidays.Contains(day);
                if ((special && i != 0) || (day.DayOfWeek == DayOfWeek.Sunday && !special) || busy.Contains((person, day)))
                {
                    continue;
                }

                if (person == onLeave && (day == leaveFrom || day == leaveFrom.AddDays(1)))
                {
                    continue;
                }

                var template = shifts[i == 3 && shifts.Count > 2 ? shifts.Count - 1 : i % Math.Min(2, shifts.Count)];
                var assignment = ShiftAssignment.Create(template, person, day, position, null, managerId, now);
                context.ShiftAssignments.Add(assignment);
                busy.Add((person, day));
                added++;
                var seed = day.Day * 7 + i;
                if (i == 2 && day.Day == 10)
                {
                    continue; // absent
                }

                var clockIn = assignment.StartsAt.AddMinutes(i == 1 && seed % 5 == 0 ? 12 : -5);
                // Morning overtime (daytime rate) for the first person, evening overtime (night rate) for the last
                var overtime = !special && ((i == 0 && day.Day is 16 or 17) || (i == staff.Count - 1 && i > 0 && day.Day == 15));
                var clockOut = overtime ? assignment.EndsAt.AddMinutes(90) : assignment.EndsAt.AddMinutes(2);
                var attendance = Attendance.Create(assignment.Id, lotId, person, clockIn);
                attendance.ClockIn(clockIn, null, null, null, false, FaceCheck.Matched, 0.8);
                attendance.ClockOut(clockOut, null, null, null, false, FaceCheck.Matched, 0.8);
                context.Attendances.Add(attendance);
                if (overtime)
                {
                    var request = OvertimeRequest.Create(assignment, assignment.EndsAt, assignment.EndsAt.AddMinutes(90), "Ở lại hỗ trợ giờ cao điểm", now);
                    request.Approve(managerId, now, "Đồng ý");
                    context.OvertimeRequests.Add(request);
                }
            }
        }

        if (onLeave != Guid.Empty)
        {
            var leave = LeaveRequest.Create(onLeave, lotId, LeaveType.Annual, leaveFrom, leaveFrom.AddDays(1), 2, "Về quê có việc gia đình", now);
            leave.Approve(managerId, now, "Đồng ý, đã sắp người thay");
            context.LeaveRequests.Add(leave);
        }

        return added;
    }

    /// <summary>
    /// Requests around today, one per state: overtime pending / approved / rejected, leave pending / rejected, a swap
    /// waiting for the colleague and one waiting for the manager.
    /// </summary>
    /// <param name="context">The Workforce database.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="managerId">The manager.</param>
    /// <param name="staff">The staff.</param>
    /// <param name="now">The current time.</param>
    /// <returns>A task.</returns>
    private static async Task SeedCurrentRequestsAsync(WorkforceDbContext context, Guid lotId, Guid managerId, List<Guid> staff, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.ToOffset(ShiftClock.VietnamOffset).DateTime);
        var near = await context.ShiftAssignments
            .Where(a => a.ParkingLotId == lotId && a.WorkDate >= today.AddDays(-7) && a.WorkDate <= today.AddDays(10))
            .OrderBy(a => a.StartsAt).ToListAsync();
        ShiftAssignment? Future(Guid person, int skip = 0) => near.Where(a => a.StaffUserId == person && a.StartsAt > now.AddHours(6)).Skip(skip).FirstOrDefault();
        ShiftAssignment? Past(Guid person) => near.LastOrDefault(a => a.StaffUserId == person && a.EndsAt < now);

        var a0 = staff[0];
        var a1 = staff.Count > 1 ? staff[1] : staff[0];
        if (Future(a0) is { } upcoming)
        {
            context.OvertimeRequests.Add(OvertimeRequest.Create(upcoming, upcoming.EndsAt, upcoming.EndsAt.AddHours(2), "Dự kiến đông xe do có sự kiện", now));
        }

        if (Past(a1) is { } done)
        {
            var rejected = OvertimeRequest.Create(done, done.EndsAt, done.EndsAt.AddHours(1), "Kiểm kê thẻ xe cuối ca", now);
            rejected.Reject(managerId, now, "Ca sau đã nhận kiểm kê");
            context.OvertimeRequests.Add(rejected);
        }

        var nextMonday = today.AddDays(7 - ((int)today.DayOfWeek + 6) % 7);
        context.LeaveRequests.Add(LeaveRequest.Create(a0, lotId, LeaveType.Annual, nextMonday.AddDays(3), nextMonday.AddDays(4), 2, "Đi khám sức khỏe định kỳ", now));
        var unpaid = LeaveRequest.Create(a1, lotId, LeaveType.Unpaid, today.AddDays(-3), today.AddDays(-3), 1, "Việc cá nhân đột xuất", now);
        unpaid.Reject(managerId, now, "Hôm đó thiếu người, vui lòng đổi ngày");
        context.LeaveRequests.Add(unpaid);

        // Swaps exchange two shifts at different times that the manager can approve: nobody ends up on overlapping
        // shifts, under 12 hours of rest or over 48 hours a week (the same rules the API enforces). Same-day pairs come
        // first. a1 → a0 waits for a0's answer, staff[2] ↔ staff[3] for the manager. Both shifts must still be ahead:
        // early in the day the colleague's morning shift of that day has already started.
        bool Allowed(Guid person, ShiftAssignment taking, ShiftAssignment givingAway)
        {
            var kept = near.Where(a => a.StaffUserId == person && a.Id != givingAway.Id).ToList();
            return !kept.Any(a => ShiftClock.Overlaps(a.StartsAt, a.EndsAt, taking.StartsAt, taking.EndsAt)) &&
                   ScheduleRules.CheckChange(person, kept.Append(taking), new HashSet<Guid> { taking.Id }).Count == 0;
        }
        (ShiftAssignment, ShiftAssignment)? Exchange(Guid requester, Guid colleague) =>
            near.Where(m => m.StaffUserId == requester && m.StartsAt > now.AddHours(6))
                .SelectMany(m => near.Where(t => t.StaffUserId == colleague && t.StartsAt != m.StartsAt && t.StartsAt > now.AddHours(6))
                    .Select(t => (m, t)))
                .Where(x => Allowed(colleague, x.m, x.t) && Allowed(requester, x.t, x.m))
                .OrderBy(x => x.m.WorkDate != x.t.WorkDate).ThenBy(x => x.m.StartsAt).ThenBy(x => x.t.StartsAt)
                .Select(x => ((ShiftAssignment, ShiftAssignment)?)x)
                .FirstOrDefault();

        if (staff.Count > 1 && Exchange(a1, a0) is var (offered, wanted))
        {
            context.ShiftSwapRequests.Add(ShiftSwapRequest.Create(offered, a0, wanted, "Mình có lịch khám bệnh, đổi ca giúp mình nhé?", now));
        }

        if (staff.Count > 3 && Exchange(staff[2], staff[3]) is var (mine, theirs))
        {
            var swap = ShiftSwapRequest.Create(mine, staff[3], theirs, "Đổi ca cho tiện đưa đón con", now);
            swap.Answer(true, now);
            context.ShiftSwapRequests.Add(swap);
        }

        await context.SaveChangesAsync();
    }
}
