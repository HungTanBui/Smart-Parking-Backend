namespace SmartParking.Workforce.Domain.Entities;

/// <summary>
/// The statutory figures used to compute pay, in force from <see cref="EffectiveFrom"/> until the next rule set.
/// Rule sets are never edited: a change of law adds a new one, so old payslips keep the figures they used.
/// </summary>
public class PayrollRuleSet
{
    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the first day the figures apply.</summary>
    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>Gets the legal basis or a note (for example the decree numbers).</summary>
    public string Note { get; private set; } = string.Empty;

    /// <summary>Gets the monthly regional minimum wage of region I.</summary>
    public decimal MinimumWageRegion1 { get; private set; }

    /// <summary>Gets the monthly regional minimum wage of region II.</summary>
    public decimal MinimumWageRegion2 { get; private set; }

    /// <summary>Gets the monthly regional minimum wage of region III.</summary>
    public decimal MinimumWageRegion3 { get; private set; }

    /// <summary>Gets the monthly regional minimum wage of region IV.</summary>
    public decimal MinimumWageRegion4 { get; private set; }

    /// <summary>Gets the hourly regional minimum wage of region I.</summary>
    public decimal MinimumHourlyRegion1 { get; private set; }

    /// <summary>Gets the hourly regional minimum wage of region II.</summary>
    public decimal MinimumHourlyRegion2 { get; private set; }

    /// <summary>Gets the hourly regional minimum wage of region III.</summary>
    public decimal MinimumHourlyRegion3 { get; private set; }

    /// <summary>Gets the hourly regional minimum wage of region IV.</summary>
    public decimal MinimumHourlyRegion4 { get; private set; }

    /// <summary>Gets the reference wage (mức tham chiếu) the social and health insurance cap is a multiple of.</summary>
    public decimal ReferenceWage { get; private set; }

    /// <summary>Gets how many reference wages cap the social and health insurance base (20).</summary>
    public decimal InsuranceCapMultiplier { get; private set; }

    /// <summary>Gets how many regional minimum wages cap the unemployment insurance base (20).</summary>
    public decimal UnemploymentCapMultiplier { get; private set; }

    /// <summary>Gets the employee social insurance rate (8%).</summary>
    public decimal EmployeeSocialRate { get; private set; }

    /// <summary>Gets the employee health insurance rate (1.5%).</summary>
    public decimal EmployeeHealthRate { get; private set; }

    /// <summary>Gets the employee unemployment insurance rate (1%).</summary>
    public decimal EmployeeUnemploymentRate { get; private set; }

    /// <summary>Gets the employer social insurance rate (17.5%: 14% pension, 3% sickness, 0.5% accidents).</summary>
    public decimal EmployerSocialRate { get; private set; }

    /// <summary>Gets the employer health insurance rate (3%).</summary>
    public decimal EmployerHealthRate { get; private set; }

    /// <summary>Gets the employer unemployment insurance rate (1%).</summary>
    public decimal EmployerUnemploymentRate { get; private set; }

    /// <summary>Gets the union fee rate paid by the employer on the social insurance base (2%).</summary>
    public decimal UnionFeeRate { get; private set; }

    /// <summary>Gets the personal family deduction per month.</summary>
    public decimal PersonalDeduction { get; private set; }

    /// <summary>Gets the family deduction per dependant per month.</summary>
    public decimal DependentDeduction { get; private set; }

    /// <summary>Gets the upper limit of tax brackets 1 to 4 (bracket 5 has no limit).</summary>
    public decimal TaxBracketLimit1 { get; private set; }

    /// <summary>Gets the upper limit of tax bracket 2.</summary>
    public decimal TaxBracketLimit2 { get; private set; }

    /// <summary>Gets the upper limit of tax bracket 3.</summary>
    public decimal TaxBracketLimit3 { get; private set; }

    /// <summary>Gets the upper limit of tax bracket 4.</summary>
    public decimal TaxBracketLimit4 { get; private set; }

    /// <summary>Gets the rate of tax bracket 1.</summary>
    public decimal TaxRate1 { get; private set; }

    /// <summary>Gets the rate of tax bracket 2.</summary>
    public decimal TaxRate2 { get; private set; }

    /// <summary>Gets the rate of tax bracket 3.</summary>
    public decimal TaxRate3 { get; private set; }

    /// <summary>Gets the rate of tax bracket 4.</summary>
    public decimal TaxRate4 { get; private set; }

    /// <summary>Gets the rate of tax bracket 5.</summary>
    public decimal TaxRate5 { get; private set; }

    /// <summary>Gets the flat withholding rate for short contracts and probation (10%).</summary>
    public decimal FlatTaxRate { get; private set; }

    /// <summary>Gets the payment from which the flat rate is withheld (2,000,000 per payment).</summary>
    public decimal FlatTaxThreshold { get; private set; }

    /// <summary>Gets the overtime multiplier on a normal day (1.5).</summary>
    public decimal OvertimeNormalRate { get; private set; }

    /// <summary>Gets the overtime multiplier on a weekly rest day (2.0).</summary>
    public decimal OvertimeRestDayRate { get; private set; }

    /// <summary>Gets the overtime multiplier on a public holiday (3.0).</summary>
    public decimal OvertimeHolidayRate { get; private set; }

    /// <summary>Gets the night work premium (0.3 of the hourly wage).</summary>
    public decimal NightPremiumRate { get; private set; }

    /// <summary>Gets the extra premium of night overtime as a share of that day's daytime rate (0.2).</summary>
    public decimal NightOvertimeExtraRate { get; private set; }

    /// <summary>Gets the share of the job's salary paid during probation (0.85).</summary>
    public decimal ProbationRate { get; private set; }

    /// <summary>Gets the monthly meal allowance that is not taxed.</summary>
    public decimal MealTaxExemptCap { get; private set; }

    /// <summary>Gets when the rule set was added.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    private PayrollRuleSet()
    {
    }

    /// <summary>
    /// Creates a rule set after checking the figures are in a sensible range.
    /// </summary>
    /// <param name="values">The figures.</param>
    /// <param name="createdAt">When it was added.</param>
    /// <returns>The rule set.</returns>
    /// <exception cref="ArgumentException">A figure is out of range.</exception>
    public static PayrollRuleSet Create(PayrollRuleValues values, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(values);
        Positive(values.MinimumWageRegion1, nameof(values.MinimumWageRegion1));
        Positive(values.MinimumWageRegion2, nameof(values.MinimumWageRegion2));
        Positive(values.MinimumWageRegion3, nameof(values.MinimumWageRegion3));
        Positive(values.MinimumWageRegion4, nameof(values.MinimumWageRegion4));
        Positive(values.MinimumHourlyRegion1, nameof(values.MinimumHourlyRegion1));
        Positive(values.MinimumHourlyRegion2, nameof(values.MinimumHourlyRegion2));
        Positive(values.MinimumHourlyRegion3, nameof(values.MinimumHourlyRegion3));
        Positive(values.MinimumHourlyRegion4, nameof(values.MinimumHourlyRegion4));
        Positive(values.ReferenceWage, nameof(values.ReferenceWage));
        Positive(values.InsuranceCapMultiplier, nameof(values.InsuranceCapMultiplier));
        Positive(values.UnemploymentCapMultiplier, nameof(values.UnemploymentCapMultiplier));
        Positive(values.PersonalDeduction, nameof(values.PersonalDeduction));
        Positive(values.DependentDeduction, nameof(values.DependentDeduction));
        foreach (var (rate, name) in new[]
                 {
                     (values.EmployeeSocialRate, nameof(values.EmployeeSocialRate)),
                     (values.EmployeeHealthRate, nameof(values.EmployeeHealthRate)),
                     (values.EmployeeUnemploymentRate, nameof(values.EmployeeUnemploymentRate)),
                     (values.EmployerSocialRate, nameof(values.EmployerSocialRate)),
                     (values.EmployerHealthRate, nameof(values.EmployerHealthRate)),
                     (values.EmployerUnemploymentRate, nameof(values.EmployerUnemploymentRate)),
                     (values.UnionFeeRate, nameof(values.UnionFeeRate)),
                     (values.TaxRate1, nameof(values.TaxRate1)), (values.TaxRate2, nameof(values.TaxRate2)),
                     (values.TaxRate3, nameof(values.TaxRate3)), (values.TaxRate4, nameof(values.TaxRate4)),
                     (values.TaxRate5, nameof(values.TaxRate5)), (values.FlatTaxRate, nameof(values.FlatTaxRate)),
                     (values.NightPremiumRate, nameof(values.NightPremiumRate)),
                     (values.NightOvertimeExtraRate, nameof(values.NightOvertimeExtraRate)),
                     (values.ProbationRate, nameof(values.ProbationRate))
                 })
        {
            if (rate is < 0 or > 1)
            {
                throw new ArgumentException($"{name} must be between 0 and 1.", name);
            }
        }

        if (values.ProbationRate < 0.85m)
        {
            throw new ArgumentException("Probation pay cannot be under 85% of the job's salary.", nameof(values.ProbationRate));
        }

        if (values.OvertimeNormalRate < 1.5m || values.OvertimeRestDayRate < 2m || values.OvertimeHolidayRate < 3m)
        {
            throw new ArgumentException("Overtime rates cannot be under 150% / 200% / 300%.", nameof(values.OvertimeNormalRate));
        }

        if (!(values.TaxBracketLimit1 > 0 && values.TaxBracketLimit1 < values.TaxBracketLimit2 &&
              values.TaxBracketLimit2 < values.TaxBracketLimit3 && values.TaxBracketLimit3 < values.TaxBracketLimit4))
        {
            throw new ArgumentException("Tax bracket limits must be positive and increasing.", nameof(values.TaxBracketLimit1));
        }

        if (values.FlatTaxThreshold < 0 || values.MealTaxExemptCap < 0)
        {
            throw new ArgumentException("Thresholds cannot be negative.", nameof(values.FlatTaxThreshold));
        }

        return new PayrollRuleSet
        {
            Id = Guid.NewGuid(),
            EffectiveFrom = values.EffectiveFrom,
            Note = (values.Note ?? string.Empty).Trim(),
            MinimumWageRegion1 = values.MinimumWageRegion1,
            MinimumWageRegion2 = values.MinimumWageRegion2,
            MinimumWageRegion3 = values.MinimumWageRegion3,
            MinimumWageRegion4 = values.MinimumWageRegion4,
            MinimumHourlyRegion1 = values.MinimumHourlyRegion1,
            MinimumHourlyRegion2 = values.MinimumHourlyRegion2,
            MinimumHourlyRegion3 = values.MinimumHourlyRegion3,
            MinimumHourlyRegion4 = values.MinimumHourlyRegion4,
            ReferenceWage = values.ReferenceWage,
            InsuranceCapMultiplier = values.InsuranceCapMultiplier,
            UnemploymentCapMultiplier = values.UnemploymentCapMultiplier,
            EmployeeSocialRate = values.EmployeeSocialRate,
            EmployeeHealthRate = values.EmployeeHealthRate,
            EmployeeUnemploymentRate = values.EmployeeUnemploymentRate,
            EmployerSocialRate = values.EmployerSocialRate,
            EmployerHealthRate = values.EmployerHealthRate,
            EmployerUnemploymentRate = values.EmployerUnemploymentRate,
            UnionFeeRate = values.UnionFeeRate,
            PersonalDeduction = values.PersonalDeduction,
            DependentDeduction = values.DependentDeduction,
            TaxBracketLimit1 = values.TaxBracketLimit1,
            TaxBracketLimit2 = values.TaxBracketLimit2,
            TaxBracketLimit3 = values.TaxBracketLimit3,
            TaxBracketLimit4 = values.TaxBracketLimit4,
            TaxRate1 = values.TaxRate1,
            TaxRate2 = values.TaxRate2,
            TaxRate3 = values.TaxRate3,
            TaxRate4 = values.TaxRate4,
            TaxRate5 = values.TaxRate5,
            FlatTaxRate = values.FlatTaxRate,
            FlatTaxThreshold = values.FlatTaxThreshold,
            OvertimeNormalRate = values.OvertimeNormalRate,
            OvertimeRestDayRate = values.OvertimeRestDayRate,
            OvertimeHolidayRate = values.OvertimeHolidayRate,
            NightPremiumRate = values.NightPremiumRate,
            NightOvertimeExtraRate = values.NightOvertimeExtraRate,
            ProbationRate = values.ProbationRate,
            MealTaxExemptCap = values.MealTaxExemptCap,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// The monthly regional minimum wage of a region.
    /// </summary>
    /// <param name="region">Region 1 to 4.</param>
    /// <returns>The minimum wage.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The region is not 1 to 4.</exception>
    public decimal MinimumWage(int region) => region switch
    {
        1 => MinimumWageRegion1,
        2 => MinimumWageRegion2,
        3 => MinimumWageRegion3,
        4 => MinimumWageRegion4,
        _ => throw new ArgumentOutOfRangeException(nameof(region), "Region must be 1 to 4.")
    };

    /// <summary>
    /// The hourly regional minimum wage of a region.
    /// </summary>
    /// <param name="region">Region 1 to 4.</param>
    /// <returns>The minimum hourly wage.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The region is not 1 to 4.</exception>
    public decimal MinimumHourly(int region) => region switch
    {
        1 => MinimumHourlyRegion1,
        2 => MinimumHourlyRegion2,
        3 => MinimumHourlyRegion3,
        4 => MinimumHourlyRegion4,
        _ => throw new ArgumentOutOfRangeException(nameof(region), "Region must be 1 to 4.")
    };

    /// <summary>
    /// Progressive personal income tax on a monthly assessable income (5 brackets).
    /// </summary>
    /// <param name="assessable">Income after insurance and family deductions; zero or more.</param>
    /// <returns>The tax, not rounded.</returns>
    public decimal ProgressiveTax(decimal assessable)
    {
        var limits = new[] { TaxBracketLimit1, TaxBracketLimit2, TaxBracketLimit3, TaxBracketLimit4, decimal.MaxValue };
        var rates = new[] { TaxRate1, TaxRate2, TaxRate3, TaxRate4, TaxRate5 };
        var tax = 0m;
        var lower = 0m;
        for (var i = 0; i < limits.Length && assessable > lower; i++)
        {
            tax += (Math.Min(assessable, limits[i]) - lower) * rates[i];
            lower = limits[i];
        }

        return tax;
    }

    /// <summary>
    /// Throws when a figure is not positive.
    /// </summary>
    /// <param name="value">The figure.</param>
    /// <param name="name">Its name.</param>
    private static void Positive(decimal value, string name)
    {
        if (value <= 0)
        {
            throw new ArgumentException($"{name} must be positive.", name);
        }
    }
}

/// <summary>The figures of a new rule set.</summary>
public sealed record PayrollRuleValues(
    DateOnly EffectiveFrom,
    string? Note,
    decimal MinimumWageRegion1,
    decimal MinimumWageRegion2,
    decimal MinimumWageRegion3,
    decimal MinimumWageRegion4,
    decimal MinimumHourlyRegion1,
    decimal MinimumHourlyRegion2,
    decimal MinimumHourlyRegion3,
    decimal MinimumHourlyRegion4,
    decimal ReferenceWage,
    decimal InsuranceCapMultiplier,
    decimal UnemploymentCapMultiplier,
    decimal EmployeeSocialRate,
    decimal EmployeeHealthRate,
    decimal EmployeeUnemploymentRate,
    decimal EmployerSocialRate,
    decimal EmployerHealthRate,
    decimal EmployerUnemploymentRate,
    decimal UnionFeeRate,
    decimal PersonalDeduction,
    decimal DependentDeduction,
    decimal TaxBracketLimit1,
    decimal TaxBracketLimit2,
    decimal TaxBracketLimit3,
    decimal TaxBracketLimit4,
    decimal TaxRate1,
    decimal TaxRate2,
    decimal TaxRate3,
    decimal TaxRate4,
    decimal TaxRate5,
    decimal FlatTaxRate,
    decimal FlatTaxThreshold,
    decimal OvertimeNormalRate,
    decimal OvertimeRestDayRate,
    decimal OvertimeHolidayRate,
    decimal NightPremiumRate,
    decimal NightOvertimeExtraRate,
    decimal ProbationRate,
    decimal MealTaxExemptCap);
