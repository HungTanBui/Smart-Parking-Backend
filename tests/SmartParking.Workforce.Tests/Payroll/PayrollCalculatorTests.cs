using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Tests.Payroll;

/// <summary>
/// Golden tests of the payroll rules. December 2026 has 27 working days (4 Sundays), so a 8,100,000 monthly wage is
/// exactly 37,500 an hour and every amount below can be checked by hand. The first cases are the worked examples of
/// the payroll plan (docs/plans/payroll-plan.md, section 4.7).
/// </summary>
public class PayrollCalculatorTests
{
    private static readonly PayrollRuleSet Rules = PayrollDefaults.RuleSets(DateTimeOffset.UtcNow)[1]; // from 1 Jul 2026
    private const int December = 27;

    private static PayrollEmployee FullTime(decimal salary, decimal position = 0, decimal responsibility = 0, decimal meal = 0, int dependents = 0) =>
        new(ContractType.FullTime, salary, position, responsibility, meal, 0, dependents, true);

    private static PayrollWork FullMonth(params PremiumWork[] premium) =>
        new(December, December, 0, 0, December * 420, 0, premium);

    private static PayslipCalculation Calc(PayrollEmployee employee, PayrollWork work, PayrollAdjustment? adjustment = null) =>
        PayrollCalculator.Calculate(Rules, 1, employee, work, adjustment ?? PayrollAdjustment.None);

    private static decimal Line(PayslipCalculation result, string code) => result.Lines.Single(l => l.Code == code).Amount;

    [Fact]
    public void PlanExample_StaffGrade3_FullMonth()
    {
        var r = Calc(FullTime(7_600_000, responsibility: 500_000, meal: 730_000), FullMonth());

        r.Gross.Should().Be(8_830_000);
        r.InsuranceBase.Should().Be(8_100_000);
        r.EmployeeInsurance.Should().Be(850_500);
        (Line(r, "BHXH"), Line(r, "BHYT"), Line(r, "BHTN")).Should().Be((648_000m, 121_500m, 81_000m));
        r.TaxableIncome.Should().Be(8_100_000); // the meal allowance is tax-free up to 730,000
        r.Tax.Should().Be(0);
        r.Net.Should().Be(7_979_500);
        r.EmployerCost.Should().Be(10_733_500); // + 21.5% insurance + 2% union fee on 8,100,000
        r.PaidDays.Should().Be(December);
    }

    [Theory]
    [InlineData(1, 0, 18_795_000)]
    [InlineData(0, 164_750, 18_630_250)]
    public void PlanExample_ManagerGrade2(int dependents, decimal tax, decimal net)
    {
        var r = Calc(FullTime(18_000_000, position: 3_000_000, dependents: dependents), FullMonth());

        r.Gross.Should().Be(21_000_000);
        r.EmployeeInsurance.Should().Be(2_205_000);
        r.Tax.Should().Be(tax);
        r.Net.Should().Be(net);
    }

    [Fact]
    public void Insurance_IsCappedAt20ReferenceWages_AndUnemploymentAt20RegionalMinimums()
    {
        var r = Calc(FullTime(60_000_000), FullMonth());

        r.InsuranceBase.Should().Be(50_600_000);
        Line(r, "BHXH").Should().Be(4_048_000);
        Line(r, "BHYT").Should().Be(759_000);
        Line(r, "BHTN").Should().Be(600_000); // 60,000,000 is under 20 × 5,310,000
    }

    [Fact]
    public void Insurance_BeforeJuly_UsesTheOldReferenceWage()
    {
        var january = PayrollDefaults.RuleSets(DateTimeOffset.UtcNow)[0];

        var r = PayrollCalculator.Calculate(january, 1, FullTime(60_000_000), FullMonth(), PayrollAdjustment.None);

        r.InsuranceBase.Should().Be(46_800_000);
    }

    [Theory]
    [InlineData(1, 5_310_000)]
    [InlineData(4, 5_000_000)] // above the region IV minimum, so no floor
    public void Insurance_IsNeverBelowTheRegionalMinimum(int region, decimal insuranceBase)
    {
        var r = PayrollCalculator.Calculate(Rules, region, FullTime(5_000_000), FullMonth(), PayrollAdjustment.None);

        r.InsuranceBase.Should().Be(insuranceBase);
    }

    [Fact]
    public void Probation_Pays85Percent_WithoutInsurance_AndWithholds10Percent()
    {
        var employee = FullTime(7_600_000) with { ContractType = ContractType.Probation, LongTermContract = false };

        var r = Calc(employee, FullMonth());

        Line(r, "BASE").Should().Be(6_460_000);
        r.EmployeeInsurance.Should().Be(0);
        r.Lines.Should().NotContain(l => l.Group == PayslipLineGroup.EmployerCost);
        r.Tax.Should().Be(646_000);
        r.Net.Should().Be(5_814_000);
    }

    [Theory]
    [InlineData(100, 300_000)] // 3,000,000: 10% withheld
    [InlineData(60, 0)] // 1,800,000: under the 2,000,000 threshold
    public void Seasonal_PaysByTheHour_AndWithholds10PercentFromTwoMillion(int hours, decimal tax)
    {
        var employee = new PayrollEmployee(ContractType.Seasonal, 6_000_000, 0, 0, 0, 30_000, 0, false);
        var work = new PayrollWork(December, hours / 8m, 0, 0, hours * 60, 0, []);

        var r = Calc(employee, work);

        Line(r, "BASE").Should().Be(hours * 30_000);
        r.EmployeeInsurance.Should().Be(0);
        r.Tax.Should().Be(tax);
    }

    [Fact]
    public void PartTime_LongContract_IsInsuredOnWhatItEarns_AndTaxedProgressively()
    {
        var employee = new PayrollEmployee(ContractType.PartTime, 6_000_000, 0, 0, 0, 40_000, 0, true);
        var work = new PayrollWork(December, 10, 0, 0, 80 * 60, 0, []);

        var r = Calc(employee, work);

        r.Gross.Should().Be(3_200_000);
        r.InsuranceBase.Should().Be(3_200_000); // no regional floor for part-time
        Line(r, "BHXH").Should().Be(256_000);
        r.Tax.Should().Be(0); // under the family deduction
    }

    [Fact]
    public void PartTime_ShortContract_IsNotInsured_AndWithholds10Percent()
    {
        var employee = new PayrollEmployee(ContractType.PartTime, 6_000_000, 0, 0, 0, 40_000, 0, false);

        var r = Calc(employee, new PayrollWork(December, 10, 0, 0, 80 * 60, 0, []));

        r.EmployeeInsurance.Should().Be(0);
        r.Tax.Should().Be(320_000);
    }

    [Fact]
    public void PartTime_EarningUnderTheReferenceWage_IsNotInsured()
    {
        var employee = new PayrollEmployee(ContractType.PartTime, 6_000_000, 0, 0, 0, 40_000, 0, true);

        var r = Calc(employee, new PayrollWork(December, 5, 0, 0, 40 * 60, 0, [])); // 1,600,000

        r.EmployeeInsurance.Should().Be(0);
    }

    [Fact]
    public void OvertimeAndHolidayWork_PayTheLegalRates_AndOnlyThe100PercentPartIsTaxed()
    {
        var r = Calc(FullTime(7_600_000, responsibility: 500_000), FullMonth(
            new PremiumWork(DayKind.Normal, true, 120, 120), // 2 h overtime after a late shift, 22:00–24:00
            new PremiumWork(DayKind.Holiday, false, 480, 0), // an 8 h shift on a holiday
            new PremiumWork(DayKind.WeeklyRest, true, 60, 0))); // 1 h overtime on Sunday

        Line(r, "OT_NORMAL_NIGHT").Should().Be(157_500); // 2 × 37,500 × (150% + 30% + 20% × 150%) = 210%
        Line(r, "WORK_HOLIDAY").Should().Be(900_000); // 8 × 37,500 × 300%
        Line(r, "OT_REST").Should().Be(75_000); // 1 × 37,500 × 200%
        r.Gross.Should().Be(9_232_500);
        r.TaxableIncome.Should().Be(8_512_500); // 8,100,000 + 2 × 37,500 + 8 × 37,500 + 37,500
        r.PremiumMinutes.Should().Be(660);
        r.EmployeeInsurance.Should().Be(850_500); // premium pay is not insured
    }

    [Fact]
    public void NightOvertimeOnAHoliday_Pays390Percent()
    {
        var r = Calc(FullTime(8_100_000), FullMonth(new PremiumWork(DayKind.Holiday, true, 60, 60)));

        Line(r, "OT_HOLIDAY_NIGHT").Should().Be(146_250); // 37,500 × (300% + 30% + 60%)
    }

    [Fact]
    public void NightWorkInNormalHours_Adds30Percent_TaxFree()
    {
        var work = FullMonth() with { NormalNightMinutes = 600 };

        var r = Calc(FullTime(8_100_000), work);

        Line(r, "NIGHT").Should().Be(112_500); // 10 × 37,500 × 30%
        r.TaxableIncome.Should().Be(8_100_000);
    }

    [Fact]
    public void ShortMonth_PaysWorkedDays_HolidaysAndPaidLeave()
    {
        var work = new PayrollWork(December, 20, 2, 3, 20 * 420, 0, []);

        var r = Calc(FullTime(7_600_000, meal: 730_000), work);

        r.PaidDays.Should().Be(25);
        Line(r, "BASE").Should().Be(7_037_037); // 7,600,000 / 27 × 25, rounded to the đồng
        Line(r, "MEAL").Should().Be(540_741); // meals only for the 20 days worked
        r.InsuranceBase.Should().Be(7_600_000); // insurance stays on the contract salary
    }

    [Fact]
    public void PaidDays_NeverExceedTheMonth()
    {
        var r = Calc(FullTime(7_600_000), new PayrollWork(December, 27, 2, 1, 0, 0, []));

        r.PaidDays.Should().Be(December);
        Line(r, "BASE").Should().Be(7_600_000);
    }

    [Fact]
    public void Adjustments_BonusIsTaxed_AdvanceAndDeductionAreWithheld_AndTheDeductionCapIsReported()
    {
        var r = Calc(FullTime(7_600_000, responsibility: 500_000, meal: 730_000), FullMonth(),
            new PayrollAdjustment(1_000_000, 500_000, 200_000, "Thưởng tháng"));

        Line(r, "BONUS").Should().Be(1_000_000);
        r.TaxableIncome.Should().Be(9_100_000);
        r.Net.Should().Be(9_830_000 - 850_500 - 500_000 - 200_000);
        r.MaxDeduction.Should().Be(2_693_850); // 30% × (9,830,000 − 850,500)
    }

    [Fact]
    public void HighIncome_UsesEveryTaxBracket()
    {
        Rules.ProgressiveTax(45_000_000).Should().Be(5_500_000); // 0.5 + 2 + 3 million
        Rules.ProgressiveTax(120_000_000).Should().Be(27_500_000); // 0.5 + 2 + 6 + 12 + 7 million
        Rules.ProgressiveTax(0).Should().Be(0);
    }

    [Fact]
    public void ANoWorkingDayMonth_IsRejected()
    {
        var act = () => Calc(FullTime(7_600_000), new PayrollWork(0, 0, 0, 0, 0, 0, []));

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(2026, 12, DayOfWeek.Sunday, 27)]
    [InlineData(2026, 2, DayOfWeek.Sunday, 24)]
    [InlineData(2026, 2, DayOfWeek.Monday, 24)]
    [InlineData(2026, 3, DayOfWeek.Monday, 26)]
    public void StandardDays_AreTheCalendarDaysMinusTheWeeklyRestDay(int year, int month, DayOfWeek rest, int expected)
    {
        PayrollCalculator.StandardDays(year, month, rest).Should().Be(expected);
    }

    [Fact]
    public void KindOf_HolidaysComeFirst_ThenTheRestDay()
    {
        var holidays = new HashSet<DateOnly> { new(2026, 4, 26) }; // Giỗ Tổ on a Sunday

        PayrollCalculator.KindOf(new DateOnly(2026, 4, 26), DayOfWeek.Sunday, holidays).Should().Be(DayKind.Holiday);
        PayrollCalculator.KindOf(new DateOnly(2026, 4, 19), DayOfWeek.Sunday, holidays).Should().Be(DayKind.WeeklyRest);
        PayrollCalculator.KindOf(new DateOnly(2026, 4, 20), DayOfWeek.Sunday, holidays).Should().Be(DayKind.Normal);
    }

    [Fact]
    public void Round_IsHalfAwayFromZero()
    {
        PayrollCalculator.Round(0.5m).Should().Be(1);
        PayrollCalculator.Round(2.5m).Should().Be(3);
        PayrollCalculator.Round(2.4999m).Should().Be(2);
    }
}
