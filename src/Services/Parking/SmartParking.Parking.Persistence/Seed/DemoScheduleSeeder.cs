using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Shared.Contracts.Seed;

namespace SmartParking.Parking.Infrastructure.Persistence.Seed;

/// <summary>
/// Fills the demo lots (lot-underground and lot-outdoor) with a full shift schedule so every local run has something to look at:
/// the demo staff from <see cref="DemoAccounts"/>, morning / afternoon / night shifts, and a rotating roster from the
/// Monday of last week to the Sunday of next week, with attendance for shifts already started.
/// Runs on every startup and only adds what is missing, so the schedule follows the current week.
/// </summary>
public static class DemoScheduleSeeder
{
    /// <summary>Marks rows made by this seeder.</summary>
    public const string Note = "demo-data";

    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>The shifts the demo lot needs (matched by name, created when missing).</summary>
    public static readonly IReadOnlyList<(string Name, TimeOnly Start, TimeOnly End, int BreakMinutes)> Shifts =
    [
        ("Ca sáng", new(6, 0), new(14, 0), 30),
        ("Ca chiều", new(14, 0), new(22, 0), 30),
        ("Ca tối", new(19, 0), new(2, 0), 30),
    ];

    /// <summary>
    /// Who works which shift on a day: staff rotate by one each day; 2 morning, 2 afternoon, 1 night, 1 off.
    /// Returns the staff indexes for each shift in <see cref="Shifts"/> order.
    /// </summary>
    public static IReadOnlyList<int[]> Roster(int dayIndex, int staffCount)
    {
        int At(int slot) => (slot + dayIndex) % staffCount;
        return [[At(0), At(1)], [At(2), At(3)], [At(4)]];
    }

    /// <summary>
    /// Roster of lot-outdoor (2 staff): they swap morning / afternoon every day; on Wednesday and Friday the second
    /// person takes the night instead. The first is off on Sunday, the second on Saturday.
    /// </summary>
    public static IReadOnlyList<int[]> OutdoorRoster(DateOnly date, int dayIndex)
    {
        var a = date.DayOfWeek == DayOfWeek.Sunday ? Array.Empty<int>() : [0];
        var b = date.DayOfWeek == DayOfWeek.Saturday ? Array.Empty<int>() : [1];
        if (date.DayOfWeek is DayOfWeek.Wednesday or DayOfWeek.Friday)
        {
            return [a, [], b];
        }

        return dayIndex % 2 == 0 ? [a, b, []] : [b, a, []];
    }

    /// <summary>Adds the demo staff, shifts, roster and attendance that are missing, for both demo lots.</summary>
    /// <param name="context">The Parking database context.</param>
    /// <param name="now">Current UTC time.</param>
    /// <returns>The number of shift assignments created.</returns>
    public static async Task<int> SeedAsync(ParkingDbContext context, DateTimeOffset now)
    {
        var staff = DemoAccounts.Staff.Select(s => s.UserId).ToList();
        var created = await SeedLotAsync(
            context, ParkingDataSeeder.UndergroundLotCode, DemoAccounts.Manager.UserId, staff,
            (_, dayIndex) => Roster(dayIndex, staff.Count), leaveLastAfternoonEmpty: true, now);
        created += await SeedLotAsync(
            context, OutdoorLotCode, DemoAccounts.OutdoorManager.UserId,
            DemoAccounts.OutdoorStaff.Select(s => s.UserId).ToList(), OutdoorRoster, leaveLastAfternoonEmpty: false, now);
        return created;
    }

    /// <summary>Code of the second demo lot ("Bãi xe ngoài trời B").</summary>
    public const string OutdoorLotCode = "lot-outdoor";

    private static async Task<int> SeedLotAsync(
        ParkingDbContext context,
        string lotCode,
        Guid managerId,
        List<Guid> staffIds,
        Func<DateOnly, int, IReadOnlyList<int[]>> roster,
        bool leaveLastAfternoonEmpty,
        DateTimeOffset now)
    {
        var lot = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == lotCode);
        if (lot is null)
        {
            return 0;
        }

        if (lot.ManagerId is null)
        {
            lot.AssignManager(managerId, managerId);
        }

        var assignedBy = lot.ManagerId ?? managerId;

        // 1. Demo staff work at the lot.
        var onDuty = await context.StaffAssignments
            .Where(a => a.IsActive && staffIds.Contains(a.StaffUserId))
            .Select(a => a.StaffUserId)
            .ToListAsync();
        foreach (var id in staffIds.Except(onDuty))
        {
            context.StaffAssignments.Add(StaffAssignment.Create(id, lot.Id, assignedBy, Note, now));
        }

        // 2. Morning / afternoon / night shifts.
        var lotShifts = await context.Shifts.Where(s => s.ParkingLotId == lot.Id && s.IsActive).ToListAsync();
        var shifts = new List<Shift>();
        foreach (var (name, start, end, breakMinutes) in Shifts)
        {
            var shift = lotShifts.FirstOrDefault(s => s.Name == name)
                ?? lotShifts.FirstOrDefault(s => s.StartTime == start && s.EndTime == end);
            if (shift is null)
            {
                shift = Shift.Create(lot.Id, name, start, end, breakMinutes, null, now);
                context.Shifts.Add(shift);
            }

            shifts.Add(shift);
        }

        var positions = await context.LotPositions
            .Where(p => p.ParkingLotId == lot.Id && p.IsActive)
            .OrderBy(p => p.SortOrder)
            .ToListAsync();
        if (positions.Count == 0)
        {
            await context.SaveChangesAsync();
            return 0;
        }

        // 3. Roster from Monday of last week to Sunday of next week; one shift per person per day.
        var today = DateOnly.FromDateTime(now.ToOffset(VietnamOffset).DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var from = monday.AddDays(-7);
        var to = monday.AddDays(13);
        var busy = (await context.ShiftAssignments
                .Where(a => staffIds.Contains(a.StaffUserId) && a.WorkDate >= from && a.WorkDate <= to)
                .Select(a => new { a.StaffUserId, a.WorkDate })
                .ToListAsync())
            .Select(a => (a.StaffUserId, a.WorkDate))
            .ToHashSet();

        var created = 0;
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var dayIndex = date.DayNumber - from.DayNumber;
            var plan = roster(date, dayIndex);
            for (var s = 0; s < shifts.Count; s++)
            {
                // Leave the afternoon of the last Sunday empty so an unstaffed shift shows on the schedule.
                if (leaveLastAfternoonEmpty && date == to && s == 1)
                {
                    continue;
                }

                for (var k = 0; k < plan[s].Length; k++)
                {
                    var staffId = staffIds[plan[s][k]];
                    // Rotation never puts the night worker on the next morning; skip days already planned by hand.
                    if (busy.Contains((staffId, date)))
                    {
                        continue;
                    }

                    var position = positions[(dayIndex + k + s) % positions.Count];
                    var assignment = ShiftAssignment.Create(shifts[s], staffId, date, position, Note, assignedBy, now);
                    context.ShiftAssignments.Add(assignment);
                    busy.Add((staffId, date));
                    created++;

                    AddAttendance(context, assignment, lot.Id, staffId, now, dayIndex * 7 + s * 3 + k);
                }
            }
        }

        await context.SaveChangesAsync();
        return created;
    }

    /// <summary>
    /// Started shifts get attendance: most finished on time, some late, a few absent or missing clock-out,
    /// and the ones in progress are clocked in only.
    /// </summary>
    private static void AddAttendance(
        ParkingDbContext context, ShiftAssignment assignment, Guid lotId, Guid staffId, DateTimeOffset now, int seed)
    {
        if (assignment.StartsAt > now)
        {
            return;
        }

        var ended = assignment.EndsAt <= now;
        if (ended && seed % 13 == 5)
        {
            return; // absent
        }

        int[] lateness = [-8, -5, -3, 0, 2, 4, 17];
        var clockIn = assignment.StartsAt.AddMinutes(lateness[seed % lateness.Length]);
        var score = 0.62 + (seed % 25) / 100.0;
        var attendance = Attendance.Create(assignment.Id, lotId, staffId, clockIn);
        attendance.ClockIn(clockIn, null, null, null, false, FaceCheck.Matched, score);
        if (ended && seed % 11 != 3)
        {
            int[] leave = [-15, 0, 3, 6, 10];
            attendance.ClockOut(assignment.EndsAt.AddMinutes(leave[seed % leave.Length]), null, null, null, false, FaceCheck.Matched, score);
        }

        context.Attendances.Add(attendance);
    }
}
