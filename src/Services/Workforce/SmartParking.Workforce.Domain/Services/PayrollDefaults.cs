using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Services;

/// <summary>
/// The figures a new Workforce database starts with: statutory rules of 2026, a sample pay scale and the 2026–2027
/// public holidays. Admins add new rule sets and holidays when the law or the official calendar changes.
/// </summary>
public static class PayrollDefaults
{
    /// <summary>
    /// The 2026 statutory rules: regional minimum wages of decree 293/2025 (from 1 Jan 2026), reference wage 2,340,000
    /// then 2,530,000 from 1 Jul 2026 (decree 161/2026), insurance rates of the 2024 social insurance law, family
    /// deductions of resolution 110/2025 and the 5 brackets of the 2025 personal income tax law.
    /// </summary>
    /// <param name="createdAt">When they are added.</param>
    /// <returns>Two rule sets, in date order.</returns>
    public static IReadOnlyList<PayrollRuleSet> RuleSets(DateTimeOffset createdAt) =>
    [
        PayrollRuleSet.Create(Values(new DateOnly(2026, 1, 1), 2_340_000m,
            "NĐ 293/2025 (lương tối thiểu vùng), mức tham chiếu 2.340.000, Luật BHXH 2024, NQ 110/2025, Luật TNCN 109/2025"), createdAt),
        PayrollRuleSet.Create(Values(new DateOnly(2026, 7, 1), 2_530_000m,
            "Mức tham chiếu 2.530.000 từ 01/7/2026 (NĐ 161/2026); các mức khác giữ nguyên"), createdAt)
    ];

    /// <summary>
    /// A sample company pay scale (labour code art. 93): staff 3 levels, shift lead 2, manager 3 (region I salaries).
    /// </summary>
    /// <returns>The grades.</returns>
    public static IReadOnlyList<PayGrade> Grades() =>
    [
        PayGrade.Create("STAFF-1", "Nhân viên bãi bậc 1", PayGradeCategory.Staff, 1, 6_000_000m, 0),
        PayGrade.Create("STAFF-2", "Nhân viên bãi bậc 2", PayGradeCategory.Staff, 2, 6_800_000m, 0),
        PayGrade.Create("STAFF-3", "Nhân viên bãi bậc 3", PayGradeCategory.Staff, 3, 7_600_000m, 0),
        PayGrade.Create("LEAD-1", "Trưởng ca bậc 1", PayGradeCategory.ShiftLead, 1, 9_000_000m, 1_000_000m),
        PayGrade.Create("LEAD-2", "Trưởng ca bậc 2", PayGradeCategory.ShiftLead, 2, 10_000_000m, 1_000_000m),
        PayGrade.Create("MGR-1", "Quản lý bãi bậc 1", PayGradeCategory.Manager, 1, 15_000_000m, 3_000_000m),
        PayGrade.Create("MGR-2", "Quản lý bãi bậc 2", PayGradeCategory.Manager, 2, 18_000_000m, 3_000_000m),
        PayGrade.Create("MGR-3", "Quản lý bãi bậc 3", PayGradeCategory.Manager, 3, 22_000_000m, 3_000_000m)
    ];

    /// <summary>
    /// The 11 paid public holidays of labour code art. 112 for 2026 and 2027, with the make-up day of a holiday on a
    /// Sunday. Lunar dates: Tết Bính Ngọ 17/02/2026, Đinh Mùi 06/02/2027; Giỗ Tổ 26/04/2026 and 16/04/2027. The
    /// Tết days and the extra National Day are the usual choice; check them against the government's yearly notice.
    /// </summary>
    /// <returns>The holidays.</returns>
    public static IReadOnlyList<PublicHoliday> Holidays() =>
    [
        PublicHoliday.Create(new DateOnly(2026, 1, 1), "Tết Dương lịch"),
        PublicHoliday.Create(new DateOnly(2026, 2, 16), "Tết Nguyên đán (29 Tết)"),
        PublicHoliday.Create(new DateOnly(2026, 2, 17), "Tết Nguyên đán (Mùng 1)"),
        PublicHoliday.Create(new DateOnly(2026, 2, 18), "Tết Nguyên đán (Mùng 2)"),
        PublicHoliday.Create(new DateOnly(2026, 2, 19), "Tết Nguyên đán (Mùng 3)"),
        PublicHoliday.Create(new DateOnly(2026, 2, 20), "Tết Nguyên đán (Mùng 4)"),
        PublicHoliday.Create(new DateOnly(2026, 4, 26), "Giỗ Tổ Hùng Vương"),
        PublicHoliday.Create(new DateOnly(2026, 4, 27), "Nghỉ bù Giỗ Tổ Hùng Vương"),
        PublicHoliday.Create(new DateOnly(2026, 4, 30), "Ngày Chiến thắng"),
        PublicHoliday.Create(new DateOnly(2026, 5, 1), "Quốc tế Lao động"),
        PublicHoliday.Create(new DateOnly(2026, 9, 1), "Quốc khánh (ngày liền kề)"),
        PublicHoliday.Create(new DateOnly(2026, 9, 2), "Quốc khánh"),
        PublicHoliday.Create(new DateOnly(2027, 1, 1), "Tết Dương lịch"),
        PublicHoliday.Create(new DateOnly(2027, 2, 5), "Tết Nguyên đán (30 Tết)"),
        PublicHoliday.Create(new DateOnly(2027, 2, 6), "Tết Nguyên đán (Mùng 1)"),
        PublicHoliday.Create(new DateOnly(2027, 2, 7), "Tết Nguyên đán (Mùng 2)"),
        PublicHoliday.Create(new DateOnly(2027, 2, 8), "Tết Nguyên đán (Mùng 3)"),
        PublicHoliday.Create(new DateOnly(2027, 2, 9), "Tết Nguyên đán (Mùng 4)"),
        PublicHoliday.Create(new DateOnly(2027, 4, 16), "Giỗ Tổ Hùng Vương"),
        PublicHoliday.Create(new DateOnly(2027, 4, 30), "Ngày Chiến thắng"),
        PublicHoliday.Create(new DateOnly(2027, 5, 1), "Quốc tế Lao động"),
        PublicHoliday.Create(new DateOnly(2027, 9, 2), "Quốc khánh"),
        PublicHoliday.Create(new DateOnly(2027, 9, 3), "Quốc khánh (ngày liền kề)")
    ];

    /// <summary>
    /// The 2026 figures with a given reference wage.
    /// </summary>
    /// <param name="effectiveFrom">First day in force.</param>
    /// <param name="referenceWage">The reference wage.</param>
    /// <param name="note">The legal basis.</param>
    /// <returns>The figures.</returns>
    public static PayrollRuleValues Values(DateOnly effectiveFrom, decimal referenceWage, string note) => new(
        effectiveFrom,
        note,
        MinimumWageRegion1: 5_310_000m,
        MinimumWageRegion2: 4_730_000m,
        MinimumWageRegion3: 4_140_000m,
        MinimumWageRegion4: 3_700_000m,
        MinimumHourlyRegion1: 25_500m,
        MinimumHourlyRegion2: 22_700m,
        MinimumHourlyRegion3: 20_000m,
        MinimumHourlyRegion4: 17_800m,
        ReferenceWage: referenceWage,
        InsuranceCapMultiplier: 20m,
        UnemploymentCapMultiplier: 20m,
        EmployeeSocialRate: 0.08m,
        EmployeeHealthRate: 0.015m,
        EmployeeUnemploymentRate: 0.01m,
        EmployerSocialRate: 0.175m,
        EmployerHealthRate: 0.03m,
        EmployerUnemploymentRate: 0.01m,
        UnionFeeRate: 0.02m,
        PersonalDeduction: 15_500_000m,
        DependentDeduction: 6_200_000m,
        TaxBracketLimit1: 10_000_000m,
        TaxBracketLimit2: 30_000_000m,
        TaxBracketLimit3: 60_000_000m,
        TaxBracketLimit4: 100_000_000m,
        TaxRate1: 0.05m,
        TaxRate2: 0.10m,
        TaxRate3: 0.20m,
        TaxRate4: 0.30m,
        TaxRate5: 0.35m,
        FlatTaxRate: 0.10m,
        FlatTaxThreshold: 2_000_000m,
        OvertimeNormalRate: 1.5m,
        OvertimeRestDayRate: 2.0m,
        OvertimeHolidayRate: 3.0m,
        NightPremiumRate: 0.30m,
        NightOvertimeExtraRate: 0.20m,
        ProbationRate: 0.85m,
        MealTaxExemptCap: 730_000m);
}
