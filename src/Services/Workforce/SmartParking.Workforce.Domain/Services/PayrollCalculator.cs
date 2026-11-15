using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Services;

/// <summary>What a person earns from in a month, as the calculator needs it.</summary>
/// <param name="ContractType">Contract type.</param>
/// <param name="MonthlySalary">Grade salary of a full-time contract.</param>
/// <param name="PositionAllowance">Monthly position allowance.</param>
/// <param name="ResponsibilityAllowance">Monthly responsibility allowance.</param>
/// <param name="MealAllowance">Monthly meal allowance for a full month of work.</param>
/// <param name="HourlyRate">Hourly rate of part-time and seasonal contracts.</param>
/// <param name="Dependents">Registered dependants.</param>
/// <param name="LongTermContract">Contract of 3 months or more.</param>
public sealed record PayrollEmployee(
    ContractType ContractType,
    decimal MonthlySalary,
    decimal PositionAllowance,
    decimal ResponsibilityAllowance,
    decimal MealAllowance,
    decimal HourlyRate,
    int Dependents,
    bool LongTermContract);

/// <summary>Work paid at a premium rate: overtime, or scheduled work on a rest day or holiday.</summary>
/// <param name="Kind">The kind of day.</param>
/// <param name="Overtime">True for approved overtime, false for a scheduled shift on a rest day or holiday.</param>
/// <param name="Minutes">Paid minutes.</param>
/// <param name="NightMinutes">The part of <paramref name="Minutes"/> between 22:00 and 06:00.</param>
public sealed record PremiumWork(DayKind Kind, bool Overtime, int Minutes, int NightMinutes);

/// <summary>A month of work.</summary>
/// <param name="StandardDays">Working days of the month (calendar days minus weekly rest days).</param>
/// <param name="WorkedDays">Normal days worked (fractions for short days).</param>
/// <param name="PaidHolidays">Public holidays on working days (paid in full to monthly contracts).</param>
/// <param name="PaidLeaveDays">Approved paid leave days (annual leave, paid personal leave).</param>
/// <param name="NormalMinutes">Paid minutes on normal days (used for hourly contracts).</param>
/// <param name="NormalNightMinutes">Their part between 22:00 and 06:00.</param>
/// <param name="Premium">Work paid at premium rates.</param>
public sealed record PayrollWork(
    int StandardDays,
    decimal WorkedDays,
    int PaidHolidays,
    decimal PaidLeaveDays,
    int NormalMinutes,
    int NormalNightMinutes,
    IReadOnlyList<PremiumWork> Premium);

/// <summary>
/// Computes one payslip from the work of a month, the pay terms and the statutory rules. Pure: no database, clock or
/// network, so every rule is covered by unit tests. Amounts are rounded to the đồng on each line.
/// </summary>
/// <remarks>
/// Rules applied (labour code 2019, decree 145/2020, social insurance law 2024, personal income tax law 2025):
/// pay by working days for monthly contracts and by hours for hourly ones; night work +30%; overtime 150% / 200% / 300%
/// and night overtime +30% +20% of the day rate; insurance on the contract salary between the regional minimum and the
/// caps; only the 100% part of premium pay and the meal allowance up to its cap are taxed; family deductions and
/// 5 progressive brackets for contracts of 3+ months, otherwise a flat 10% from 2,000,000; damage deductions are
/// limited to 30% of the pay after insurance and tax.
/// </remarks>
public static class PayrollCalculator
{
    private const decimal HoursPerDay = 8m;
    private const decimal DeductionShareCap = 0.30m;

    /// <summary>
    /// Computes the payslip.
    /// </summary>
    /// <param name="rules">The statutory rules in force.</param>
    /// <param name="region">The lot's minimum-wage region, 1 to 4.</param>
    /// <param name="employee">The pay terms.</param>
    /// <param name="work">The month of work.</param>
    /// <param name="adjustment">Bonus, advance and deduction.</param>
    /// <returns>The lines and totals.</returns>
    /// <exception cref="ArgumentException">The month has no working day.</exception>
    public static PayslipCalculation Calculate(
        PayrollRuleSet rules,
        int region,
        PayrollEmployee employee,
        PayrollWork work,
        PayrollAdjustment adjustment)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(adjustment);
        if (work.StandardDays <= 0)
        {
            throw new ArgumentException("The month must have at least one working day.", nameof(work));
        }

        var lines = new List<PayslipCalculationLine>();
        var n = work.StandardDays;
        var monthly = employee.ContractType is ContractType.FullTime or ContractType.Probation;

        // 1. Pay for the time worked
        decimal hourly;
        decimal paidDays;
        decimal basePay;
        if (monthly)
        {
            var share = employee.ContractType == ContractType.Probation ? rules.ProbationRate : 1m;
            var salary = employee.MonthlySalary * share;
            paidDays = Math.Min(n, work.WorkedDays + work.PaidHolidays + work.PaidLeaveDays);
            basePay = Round(salary / n * paidDays);
            lines.Add(Earning("BASE", employee.ContractType == ContractType.Probation
                ? $"Lương thử việc ({share:P0}) theo ngày công"
                : "Lương theo ngày công", paidDays, salary / n, basePay));
            AddProrated(lines, "POSITION", "Phụ cấp chức vụ", employee.PositionAllowance, n, paidDays);
            AddProrated(lines, "RESPONSIBILITY", "Phụ cấp trách nhiệm", employee.ResponsibilityAllowance, n, paidDays);
            hourly = (salary + employee.PositionAllowance + employee.ResponsibilityAllowance) / n / HoursPerDay;
        }
        else
        {
            hourly = employee.HourlyRate;
            var hours = work.NormalMinutes / 60m;
            paidDays = work.WorkedDays;
            basePay = Round(hourly * hours);
            lines.Add(Earning("BASE", "Lương theo giờ làm", hours, hourly, basePay));
        }

        // 2. Night work in normal hours: +30%, all of it tax-free
        var exempt = 0m;
        if (work.NormalNightMinutes > 0)
        {
            var night = Round(hourly * rules.NightPremiumRate * work.NormalNightMinutes / 60m);
            lines.Add(Earning("NIGHT", "Phụ cấp làm đêm (30%)", work.NormalNightMinutes / 60m, hourly * rules.NightPremiumRate, night));
            exempt += night;
        }

        // 3. Overtime and rest-day/holiday work: only the 100% part is taxed
        var premiumMinutes = 0;
        foreach (var group in work.Premium.Where(p => p.Minutes > 0).GroupBy(p => (p.Kind, p.Overtime)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Overtime))
        {
            var minutes = group.Sum(p => p.Minutes);
            var nightMinutes = Math.Min(minutes, group.Sum(p => p.NightMinutes));
            var dayMinutes = minutes - nightMinutes;
            var rate = DayRate(rules, group.Key.Kind);
            var nightRate = rate + rules.NightPremiumRate + rules.NightOvertimeExtraRate * rate;
            var (code, label) = PremiumLabel(group.Key.Kind, group.Key.Overtime);
            if (dayMinutes > 0)
            {
                var amount = Round(hourly * rate * dayMinutes / 60m);
                lines.Add(Earning(code, $"{label} ({rate:P0})", dayMinutes / 60m, hourly * rate, amount));
                exempt += amount - Round(hourly * dayMinutes / 60m);
            }

            if (nightMinutes > 0)
            {
                var amount = Round(hourly * nightRate * nightMinutes / 60m);
                lines.Add(Earning(code + "_NIGHT", $"{label}, ban đêm ({nightRate:P0})", nightMinutes / 60m, hourly * nightRate, amount));
                exempt += amount - Round(hourly * nightMinutes / 60m);
            }

            premiumMinutes += minutes;
        }

        // 4. Meal allowance by days worked; tax-free up to the cap
        var meal = 0m;
        if (employee.MealAllowance > 0 && work.WorkedDays > 0)
        {
            var mealDays = Math.Min(n, work.WorkedDays);
            meal = Round(employee.MealAllowance / n * mealDays);
            lines.Add(Earning("MEAL", "Tiền ăn giữa ca", mealDays, employee.MealAllowance / n, meal));
            exempt += Math.Min(meal, rules.MealTaxExemptCap);
        }

        if (adjustment.Bonus > 0)
        {
            lines.Add(Earning("BONUS", "Thưởng", null, null, Round(adjustment.Bonus)));
        }

        var gross = lines.Sum(l => l.Amount);

        // 5. Compulsory insurance
        var insuranceBase = 0m;
        var employeeInsurance = 0m;
        var employerCost = gross;
        var insured = employee.ContractType == ContractType.FullTime ||
                      (employee.ContractType == ContractType.PartTime && employee.LongTermContract && basePay >= rules.ReferenceWage);
        if (insured)
        {
            var minimum = rules.MinimumWage(region);
            var contract = monthly
                ? employee.MonthlySalary + employee.PositionAllowance + employee.ResponsibilityAllowance
                : basePay;
            var floor = monthly ? minimum : 0m;
            insuranceBase = Math.Clamp(contract, floor, rules.InsuranceCapMultiplier * rules.ReferenceWage);
            var unemploymentBase = Math.Clamp(contract, floor, rules.UnemploymentCapMultiplier * minimum);

            var social = Round(insuranceBase * rules.EmployeeSocialRate);
            var health = Round(insuranceBase * rules.EmployeeHealthRate);
            var unemployment = Round(unemploymentBase * rules.EmployeeUnemploymentRate);
            lines.Add(Deduction("BHXH", "Bảo hiểm xã hội", insuranceBase, rules.EmployeeSocialRate, social));
            lines.Add(Deduction("BHYT", "Bảo hiểm y tế", insuranceBase, rules.EmployeeHealthRate, health));
            lines.Add(Deduction("BHTN", "Bảo hiểm thất nghiệp", unemploymentBase, rules.EmployeeUnemploymentRate, unemployment));
            employeeInsurance = social + health + unemployment;

            var employerLines = new[]
            {
                Employer("EMP_BHXH", "BHXH (doanh nghiệp đóng)", insuranceBase, rules.EmployerSocialRate),
                Employer("EMP_BHYT", "BHYT (doanh nghiệp đóng)", insuranceBase, rules.EmployerHealthRate),
                Employer("EMP_BHTN", "BHTN (doanh nghiệp đóng)", unemploymentBase, rules.EmployerUnemploymentRate),
                Employer("UNION", "Kinh phí công đoàn", insuranceBase, rules.UnionFeeRate)
            };
            lines.AddRange(employerLines);
            employerCost += employerLines.Sum(l => l.Amount);
        }

        // 6. Personal income tax
        var taxable = Math.Max(0, gross - exempt);
        var progressive = employee.ContractType == ContractType.FullTime ||
                          (employee.ContractType == ContractType.PartTime && employee.LongTermContract);
        decimal assessable;
        decimal tax;
        if (progressive)
        {
            assessable = Math.Max(0, taxable - employeeInsurance - rules.PersonalDeduction - rules.DependentDeduction * employee.Dependents);
            tax = Round(rules.ProgressiveTax(assessable));
            lines.Add(Deduction("PIT", "Thuế TNCN (biểu lũy tiến)", assessable, null, tax));
        }
        else
        {
            assessable = taxable >= rules.FlatTaxThreshold ? taxable : 0;
            tax = Round(assessable * rules.FlatTaxRate);
            lines.Add(Deduction("PIT", $"Thuế TNCN khấu trừ {rules.FlatTaxRate:P0}", assessable, rules.FlatTaxRate, tax));
        }

        // 7. Advance and damage deduction
        var maxDeduction = Round(DeductionShareCap * Math.Max(0, gross - employeeInsurance - tax));
        if (adjustment.Advance > 0)
        {
            lines.Add(Deduction("ADVANCE", "Tạm ứng lương", null, null, Round(adjustment.Advance)));
        }

        if (adjustment.Deduction > 0)
        {
            lines.Add(Deduction("DAMAGE", "Khấu trừ bồi thường thiệt hại", null, null, Round(adjustment.Deduction)));
        }

        var net = gross - employeeInsurance - tax - Round(adjustment.Advance) - Round(adjustment.Deduction);
        return new PayslipCalculation(paidDays, premiumMinutes, gross, insuranceBase, employeeInsurance, taxable, assessable, tax,
            maxDeduction, net, employerCost, lines);
    }

    /// <summary>
    /// Working days of a month: calendar days minus the weekly rest day (holidays stay working days, paid in full).
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month.</param>
    /// <param name="weeklyRestDay">The weekly rest day.</param>
    /// <returns>The number of working days.</returns>
    public static int StandardDays(int year, int month, DayOfWeek weeklyRestDay)
    {
        var days = DateTime.DaysInMonth(year, month);
        return Enumerable.Range(1, days).Count(d => new DateOnly(year, month, d).DayOfWeek != weeklyRestDay);
    }

    /// <summary>
    /// The kind of a date for pay purposes.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <param name="weeklyRestDay">The weekly rest day.</param>
    /// <param name="holidays">The public holidays.</param>
    /// <returns>Holiday, weekly rest day or normal day.</returns>
    public static DayKind KindOf(DateOnly date, DayOfWeek weeklyRestDay, IReadOnlySet<DateOnly> holidays) =>
        holidays.Contains(date) ? DayKind.Holiday : date.DayOfWeek == weeklyRestDay ? DayKind.WeeklyRest : DayKind.Normal;

    /// <summary>
    /// Rounds to the đồng (half away from zero).
    /// </summary>
    /// <param name="value">The amount.</param>
    /// <returns>The rounded amount.</returns>
    public static decimal Round(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The daytime rate of premium work on a kind of day.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="kind">The kind of day.</param>
    /// <returns>The multiplier of the hourly wage.</returns>
    private static decimal DayRate(PayrollRuleSet rules, DayKind kind) => kind switch
    {
        DayKind.Holiday => rules.OvertimeHolidayRate,
        DayKind.WeeklyRest => rules.OvertimeRestDayRate,
        _ => rules.OvertimeNormalRate
    };

    /// <summary>
    /// Code and label of premium work.
    /// </summary>
    /// <param name="kind">The kind of day.</param>
    /// <param name="overtime">Approved overtime or a scheduled shift.</param>
    /// <returns>The code and label.</returns>
    private static (string Code, string Label) PremiumLabel(DayKind kind, bool overtime) => (kind, overtime) switch
    {
        (DayKind.Holiday, true) => ("OT_HOLIDAY", "Làm thêm giờ ngày lễ"),
        (DayKind.Holiday, false) => ("WORK_HOLIDAY", "Làm việc ngày lễ"),
        (DayKind.WeeklyRest, true) => ("OT_REST", "Làm thêm giờ ngày nghỉ tuần"),
        (DayKind.WeeklyRest, false) => ("WORK_REST", "Làm việc ngày nghỉ tuần"),
        _ => ("OT_NORMAL", "Làm thêm giờ ngày thường")
    };

    /// <summary>
    /// Adds a monthly allowance paid by working days.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="code">The code.</param>
    /// <param name="label">The label.</param>
    /// <param name="monthly">The monthly amount.</param>
    /// <param name="standardDays">Working days of the month.</param>
    /// <param name="paidDays">Days paid.</param>
    private static void AddProrated(List<PayslipCalculationLine> lines, string code, string label, decimal monthly, int standardDays, decimal paidDays)
    {
        if (monthly > 0)
        {
            lines.Add(Earning(code, label, paidDays, monthly / standardDays, Round(monthly / standardDays * paidDays)));
        }
    }

    /// <summary>Builds an income line.</summary>
    /// <param name="code">Code.</param>
    /// <param name="label">Label.</param>
    /// <param name="quantity">Days or hours.</param>
    /// <param name="rate">Unit rate.</param>
    /// <param name="amount">Rounded amount.</param>
    /// <returns>The line.</returns>
    private static PayslipCalculationLine Earning(string code, string label, decimal? quantity, decimal? rate, decimal amount) =>
        new(code, label, PayslipLineGroup.Earning, quantity, rate is { } r ? Math.Round(r, 2) : null, amount);

    /// <summary>Builds a withheld line.</summary>
    /// <param name="code">Code.</param>
    /// <param name="label">Label.</param>
    /// <param name="quantity">Base amount.</param>
    /// <param name="rate">Percentage.</param>
    /// <param name="amount">Rounded amount.</param>
    /// <returns>The line.</returns>
    private static PayslipCalculationLine Deduction(string code, string label, decimal? quantity, decimal? rate, decimal amount) =>
        new(code, label, PayslipLineGroup.Deduction, quantity, rate, amount);

    /// <summary>Builds an employer-paid line.</summary>
    /// <param name="code">Code.</param>
    /// <param name="label">Label.</param>
    /// <param name="basis">Contribution base.</param>
    /// <param name="rate">Percentage.</param>
    /// <returns>The line.</returns>
    private static PayslipCalculationLine Employer(string code, string label, decimal basis, decimal rate) =>
        new(code, label, PayslipLineGroup.EmployerCost, basis, rate, Round(basis * rate));
}
