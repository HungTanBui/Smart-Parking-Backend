using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Payroll;

/// <summary>
/// Gathers a month of work and computes the payslips of a period. A lot period pays the lot's staff from the locked
/// attendance; the managers' period (no lot) pays every manager grade for the full month (managers do not clock in).
/// </summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="requests">Overtime and leave.</param>
/// <param name="assignments">Shift assignments.</param>
/// <param name="attendances">Attendance.</param>
/// <param name="lots">Parking service (staff on duty).</param>
/// <param name="directory">Staff names.</param>
public sealed class PayrollRunner(
    IPayrollRepository payroll,
    IStaffRequestRepository requests,
    IShiftAssignmentRepository assignments,
    IAttendanceRepository attendances,
    IParkingLotGateway lots,
    IStaffDirectory directory)
{
    /// <summary>
    /// Computes every payslip of the period and stores them on it (draft only).
    /// </summary>
    /// <param name="period">The draft period.</param>
    /// <param name="adjustments">Bonus, advance and deduction by person (kept across recalculations).</param>
    /// <param name="now">The current time.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the period holds the new payslips.</returns>
    /// <exception cref="NotFoundException">No rule set is in force for the month.</exception>
    /// <exception cref="BusinessRuleException">A damage deduction is over 30% of the pay after insurance and tax.</exception>
    public async Task RunAsync(PayrollPeriod period, IReadOnlyDictionary<Guid, PayrollAdjustment> adjustments, DateTimeOffset now, CancellationToken ct)
    {
        var rules = await payroll.GetRuleSetInForceAsync(period.LastDay, ct)
            ?? throw new NotFoundException(PayrollMessages.RuleSetNotFoundCode, null, PayrollMessages.RuleSetNotFound);
        var setting = period.ParkingLotId is { } lotId
            ? await payroll.GetLotSettingAsync(lotId, ct) ?? LotPayrollSetting.Default(lotId)
            : null;
        var restDay = setting?.WeeklyRestDay ?? DayOfWeek.Sunday;
        var region = setting?.Region ?? 1;
        var holidays = (await payroll.GetHolidaysAsync(period.FirstDay, period.LastDay, ct)).Select(h => h.Date).ToHashSet();
        var standardDays = PayrollCalculator.StandardDays(period.Year, period.Month, restDay);
        var paidHolidays = holidays.Count(d => d.DayOfWeek != restDay);

        var work = period.ParkingLotId is { } lot
            ? await LotWorkAsync(lot, period, restDay, holidays, standardDays, paidHolidays, ct)
            : await ManagerWorkAsync(standardDays, paidHolidays, ct);

        var profiles = (await payroll.GetProfilesAsync(work.Keys.ToList(), ct)).ToDictionary(p => p.StaffUserId);
        var names = (await directory.GetByIdsAsync(work.Keys.ToList(), ct)).Found;
        var payslips = new List<Payslip>();
        foreach (var (staffId, month) in work)
        {
            if (!profiles.TryGetValue(staffId, out var profile))
            {
                continue;
            }

            var adjustment = adjustments.GetValueOrDefault(staffId) ?? PayrollAdjustment.None;
            var employee = new PayrollEmployee(profile.ContractType, profile.PayGrade.MonthlySalary, profile.PayGrade.PositionAllowance,
                profile.ResponsibilityAllowance, profile.MealAllowance, profile.HourlyRate, profile.Dependents, profile.LongTermContract);
            var result = PayrollCalculator.Calculate(rules, region, employee, month, adjustment);
            if (adjustment.Deduction > result.MaxDeduction)
            {
                throw new BusinessRuleException(PayrollMessages.DeductionTooHigh, PayrollMessages.DeductionTooHighCode);
            }

            var name = names.TryGetValue(staffId, out var info) ? info.FullName : staffId.ToString();
            payslips.Add(Payslip.Create(period.Id, staffId, name, profile.PayGrade.Title, profile.ContractType, adjustment, result));
        }

        var missing = work.Keys.Where(id => !profiles.ContainsKey(id)).ToList();
        period.SetCalculation(rules.Id, standardDays, payslips.OrderBy(p => p.StaffName, StringComparer.CurrentCultureIgnoreCase), missing, now);
    }

    /// <summary>
    /// The month of work of everyone with a shift, approved leave or a current duty at the lot.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="period">The period.</param>
    /// <param name="restDay">The lot's weekly rest day.</param>
    /// <param name="holidays">The month's holidays.</param>
    /// <param name="standardDays">Working days of the month.</param>
    /// <param name="paidHolidays">Holidays on working days.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The work by person.</returns>
    private async Task<Dictionary<Guid, PayrollWork>> LotWorkAsync(
        Guid lotId,
        PayrollPeriod period,
        DayOfWeek restDay,
        IReadOnlySet<DateOnly> holidays,
        int standardDays,
        int paidHolidays,
        CancellationToken ct)
    {
        var shifts = await assignments.GetByLotAndDateRangeAsync(lotId, period.FirstDay, period.LastDay, ct);
        var attendanceByShift = (await attendances.GetByAssignmentIdsAsync(shifts.Select(s => s.Id).ToList(), ct))
            .ToDictionary(a => a.ShiftAssignmentId);
        // Overtime extends a shift of the same lot and work date, so its attendance is among the month's
        var overtime = await requests.GetApprovedOvertimeByLotAsync(lotId, period.FirstDay, period.LastDay, ct);

        var staff = shifts.Select(s => s.StaffUserId)
            .Concat((await lots.GetActiveAssignmentsByLotIdAsync(lotId, ct)).Select(a => a.StaffUserId))
            .ToHashSet();
        var leave = await requests.GetApprovedLeaveAsync(staff.ToList(), period.FirstDay, period.LastDay, ct);

        var result = new Dictionary<Guid, PayrollWork>();
        foreach (var staffId in staff)
        {
            var normalMinutes = 0;
            var normalNight = 0;
            var dayShare = new Dictionary<DateOnly, decimal>();
            var premium = new List<PremiumWork>();
            foreach (var shift in shifts.Where(s => s.StaffUserId == staffId))
            {
                if (!attendanceByShift.TryGetValue(shift.Id, out var a) || a.ClockInAt is not { } clockIn || a.ClockOutAt is not { } clockOut)
                {
                    continue; // absent or no clock-out: nothing worked to pay
                }

                var paid = ShiftClock.PaidWorkedMinutes(shift, clockIn, clockOut);
                var night = ShiftClock.PaidNightMinutes(shift, clockIn, clockOut);
                var kind = PayrollCalculator.KindOf(shift.WorkDate, restDay, holidays);
                if (kind == DayKind.Normal)
                {
                    normalMinutes += paid;
                    normalNight += night;
                    var scheduled = Math.Max(1, ShiftClock.PaidWorkedMinutes(shift, shift.StartsAt, shift.EndsAt));
                    dayShare[shift.WorkDate] = dayShare.GetValueOrDefault(shift.WorkDate) + Math.Min(1m, (decimal)paid / scheduled);
                }
                else
                {
                    // A shift the manager scheduled on a rest day or holiday is overtime the manager already approved
                    premium.Add(new PremiumWork(kind, false, paid, night));
                }
            }

            foreach (var ot in overtime.Where(o => o.StaffUserId == staffId))
            {
                if (attendanceByShift.TryGetValue(ot.ShiftAssignmentId, out var a) && a.ClockInAt is { } clockIn && a.ClockOutAt is { } clockOut)
                {
                    var (from, to) = ot.WorkedWindow(clockIn, clockOut);
                    var minutes = (int)(to - from).TotalMinutes;
                    premium.Add(new PremiumWork(PayrollCalculator.KindOf(ot.WorkDate, restDay, holidays), true, minutes, ShiftClock.NightMinutes(from, to)));
                }
            }

            var paidLeave = leave.Where(l => l.StaffUserId == staffId && l.IsPaid)
                .Sum(l => WorkingDays(Max(l.FromDate, period.FirstDay), Min(l.ToDate, period.LastDay), restDay, holidays));
            var workedDays = dayShare.Values.Sum(v => Math.Min(1m, v));
            result[staffId] = new PayrollWork(standardDays, workedDays, paidHolidays, paidLeave, normalMinutes, normalNight, premium);
        }

        return result;
    }

    /// <summary>
    /// The managers' month: every day of the month counts as worked (managers do not clock in).
    /// </summary>
    /// <param name="standardDays">Working days of the month.</param>
    /// <param name="paidHolidays">Holidays on working days.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The work by manager.</returns>
    private async Task<Dictionary<Guid, PayrollWork>> ManagerWorkAsync(int standardDays, int paidHolidays, CancellationToken ct) =>
        (await payroll.GetProfilesByCategoryAsync(PayGradeCategory.Manager, ct))
        .ToDictionary(p => p.StaffUserId, _ => new PayrollWork(standardDays, standardDays - paidHolidays, paidHolidays, 0, 0, 0, []));

    /// <summary>
    /// Working days between two dates (weekly rest day and holidays excluded).
    /// </summary>
    /// <param name="from">First date.</param>
    /// <param name="to">Last date.</param>
    /// <param name="restDay">Weekly rest day.</param>
    /// <param name="holidays">Holidays.</param>
    /// <returns>The days; zero when the range is empty.</returns>
    public static int WorkingDays(DateOnly from, DateOnly to, DayOfWeek restDay, IReadOnlySet<DateOnly> holidays)
    {
        var days = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (PayrollCalculator.KindOf(d, restDay, holidays) == DayKind.Normal)
            {
                days++;
            }
        }

        return days;
    }

    /// <summary>The later of two dates.</summary>
    /// <param name="a">A date.</param>
    /// <param name="b">Another date.</param>
    /// <returns>The later one.</returns>
    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    /// <summary>The earlier of two dates.</summary>
    /// <param name="a">A date.</param>
    /// <param name="b">Another date.</param>
    /// <returns>The earlier one.</returns>
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
