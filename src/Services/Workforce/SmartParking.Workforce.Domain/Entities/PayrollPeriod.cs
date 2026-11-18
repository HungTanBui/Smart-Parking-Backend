using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

/// <summary>
/// One month of pay for one lot's staff, run by the lot's manager. Moves Draft → Approved → Finalized → Paid;
/// once approved it is never changed, mistakes are corrected in a later month.
/// </summary>
public class PayrollPeriod
{
    private readonly List<Payslip> _payslips = [];

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the lot.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the year.</summary>
    public int Year { get; private set; }

    /// <summary>Gets the month, 1 to 12.</summary>
    public int Month { get; private set; }

    /// <summary>Gets the workflow state.</summary>
    public PayrollPeriodStatus Status { get; private set; }

    /// <summary>Gets the rule set the payslips were computed with.</summary>
    public Guid RuleSetId { get; private set; }

    /// <summary>Gets the working days of the month (calendar days minus weekly rest days).</summary>
    public int StandardDays { get; private set; }

    /// <summary>Gets the people with work in the month but no salary profile (comma-separated ids).</summary>
    public string MissingProfiles { get; private set; } = string.Empty;

    /// <summary>Gets who created the period.</summary>
    public Guid CreatedBy { get; private set; }

    /// <summary>Gets when it was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets when the payslips were last computed.</summary>
    public DateTimeOffset CalculatedAt { get; private set; }

    /// <summary>Gets who approved it.</summary>
    public Guid? ApprovedBy { get; private set; }

    /// <summary>Gets when it was approved.</summary>
    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Gets who finalized it.</summary>
    public Guid? FinalizedBy { get; private set; }

    /// <summary>Gets when it was finalized.</summary>
    public DateTimeOffset? FinalizedAt { get; private set; }

    /// <summary>Gets the payment date.</summary>
    public DateOnly? PaidOn { get; private set; }

    /// <summary>Gets the payslips.</summary>
    public IReadOnlyList<Payslip> Payslips => _payslips;

    private PayrollPeriod()
    {
    }

    /// <summary>
    /// Creates a draft period.
    /// </summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="year">The year, 2000 to 2100.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <param name="by">Who creates it (the lot's manager).</param>
    /// <param name="at">When.</param>
    /// <returns>The draft period, without payslips yet.</returns>
    /// <exception cref="ArgumentException">The lot is missing or the month is invalid.</exception>
    public static PayrollPeriod Create(Guid parkingLotId, int year, int month, Guid by, DateTimeOffset at)
    {
        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("A payroll period belongs to a lot.", nameof(parkingLotId));
        }

        if (year is < 2000 or > 2100 || month is < 1 or > 12)
        {
            throw new ArgumentException("Invalid payroll month.", nameof(month));
        }

        return new PayrollPeriod
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            Year = year,
            Month = month,
            Status = PayrollPeriodStatus.Draft,
            CreatedBy = by,
            CreatedAt = at.ToUniversalTime(),
            CalculatedAt = at.ToUniversalTime()
        };
    }

    /// <summary>Gets the first day of the month.</summary>
    public DateOnly FirstDay => new(Year, Month, 1);

    /// <summary>Gets the last day of the month.</summary>
    public DateOnly LastDay => FirstDay.AddMonths(1).AddDays(-1);

    /// <summary>
    /// Replaces the payslips with a new calculation (draft only).
    /// </summary>
    /// <param name="ruleSetId">The rule set used.</param>
    /// <param name="standardDays">Working days of the month.</param>
    /// <param name="payslips">The new payslips.</param>
    /// <param name="missingProfiles">People left out for lack of a salary profile.</param>
    /// <param name="at">When.</param>
    /// <exception cref="InvalidOperationException">The period is no longer a draft.</exception>
    public void SetCalculation(Guid ruleSetId, int standardDays, IEnumerable<Payslip> payslips, IEnumerable<Guid> missingProfiles, DateTimeOffset at)
    {
        EnsureDraft();
        RuleSetId = ruleSetId;
        StandardDays = standardDays;
        _payslips.Clear();
        _payslips.AddRange(payslips);
        MissingProfiles = string.Join(',', missingProfiles);
        CalculatedAt = at.ToUniversalTime();
    }

    /// <summary>
    /// The ids of the people left out for lack of a salary profile.
    /// </summary>
    /// <returns>The ids.</returns>
    public IReadOnlyList<Guid> MissingProfileIds() =>
        MissingProfiles.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();

    /// <summary>
    /// Approves the draft.
    /// </summary>
    /// <param name="by">The lot's manager.</param>
    /// <param name="at">When.</param>
    public void Approve(Guid by, DateTimeOffset at)
    {
        Move(PayrollPeriodStatus.Draft, PayrollPeriodStatus.Approved);
        ApprovedBy = by;
        ApprovedAt = at.ToUniversalTime();
    }

    /// <summary>
    /// Sends an approved period back to draft for corrections.
    /// </summary>
    public void Reopen()
    {
        Move(PayrollPeriodStatus.Approved, PayrollPeriodStatus.Draft);
        ApprovedBy = null;
        ApprovedAt = null;
    }

    /// <summary>
    /// Finalizes the approved period: payslips become visible to the staff.
    /// </summary>
    /// <param name="by">The lot's manager.</param>
    /// <param name="at">When.</param>
    public void Finalize(Guid by, DateTimeOffset at)
    {
        Move(PayrollPeriodStatus.Approved, PayrollPeriodStatus.Finalized);
        FinalizedBy = by;
        FinalizedAt = at.ToUniversalTime();
    }

    /// <summary>
    /// Records the payment of a finalized period.
    /// </summary>
    /// <param name="paidOn">The payment date.</param>
    public void MarkPaid(DateOnly paidOn)
    {
        Move(PayrollPeriodStatus.Finalized, PayrollPeriodStatus.Paid);
        PaidOn = paidOn;
    }

    /// <summary>
    /// Throws unless the period is a draft.
    /// </summary>
    /// <exception cref="InvalidOperationException">The period is not a draft.</exception>
    public void EnsureDraft()
    {
        if (Status != PayrollPeriodStatus.Draft)
        {
            throw new InvalidOperationException("Only a draft payroll period can be changed.");
        }
    }

    /// <summary>
    /// Moves to the next state.
    /// </summary>
    /// <param name="from">The state required.</param>
    /// <param name="to">The new state.</param>
    /// <exception cref="InvalidOperationException">The period is not in the required state.</exception>
    private void Move(PayrollPeriodStatus from, PayrollPeriodStatus to)
    {
        if (Status != from)
        {
            throw new InvalidOperationException($"The payroll period must be {from} to become {to}.");
        }

        Status = to;
    }
}

/// <summary>One person's pay for a period, with every line printed on the payslip (labour code art. 95).</summary>
public class Payslip
{
    private readonly List<PayslipLine> _lines = [];

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the period.</summary>
    public Guid PayrollPeriodId { get; private set; }

    /// <summary>Gets the person.</summary>
    public Guid StaffUserId { get; private set; }

    /// <summary>Gets the person's name when the payslip was computed.</summary>
    public string StaffName { get; private set; } = string.Empty;

    /// <summary>Gets the grade title used.</summary>
    public string GradeTitle { get; private set; } = string.Empty;

    /// <summary>Gets the contract type used.</summary>
    public ContractType ContractType { get; private set; }

    /// <summary>Gets the days paid at the daily rate (worked days plus paid holidays).</summary>
    public decimal PaidDays { get; private set; }

    /// <summary>Gets the overtime and rest/holiday work minutes paid at premium rates.</summary>
    public int PremiumMinutes { get; private set; }

    /// <summary>Gets the total income.</summary>
    public decimal Gross { get; private set; }

    /// <summary>Gets the employee insurance (social, health, unemployment).</summary>
    public decimal EmployeeInsurance { get; private set; }

    /// <summary>Gets the taxable income.</summary>
    public decimal TaxableIncome { get; private set; }

    /// <summary>Gets the income the tax rates were applied to.</summary>
    public decimal AssessableIncome { get; private set; }

    /// <summary>Gets the personal income tax.</summary>
    public decimal Tax { get; private set; }

    /// <summary>Gets the bonus entered by the manager.</summary>
    public decimal Bonus { get; private set; }

    /// <summary>Gets the salary advance taken back.</summary>
    public decimal Advance { get; private set; }

    /// <summary>Gets the damage compensation withheld (at most 30% of the pay after insurance and tax).</summary>
    public decimal Deduction { get; private set; }

    /// <summary>Gets the note of the adjustments.</summary>
    public string? AdjustmentNote { get; private set; }

    /// <summary>Gets the take-home pay.</summary>
    public decimal Net { get; private set; }

    /// <summary>Gets the employer's total cost.</summary>
    public decimal EmployerCost { get; private set; }

    /// <summary>Gets the lines.</summary>
    public IReadOnlyList<PayslipLine> Lines => _lines;

    private Payslip()
    {
    }

    /// <summary>
    /// Creates a payslip from a calculation.
    /// </summary>
    /// <param name="periodId">The period.</param>
    /// <param name="staffUserId">The person.</param>
    /// <param name="staffName">The person's name.</param>
    /// <param name="gradeTitle">The grade title.</param>
    /// <param name="contractType">The contract type.</param>
    /// <param name="adjustments">The manager's bonus, advance and deduction.</param>
    /// <param name="result">The calculation.</param>
    /// <returns>The payslip.</returns>
    public static Payslip Create(
        Guid periodId,
        Guid staffUserId,
        string staffName,
        string gradeTitle,
        ContractType contractType,
        PayrollAdjustment adjustments,
        PayslipCalculation result)
    {
        ArgumentNullException.ThrowIfNull(adjustments);
        ArgumentNullException.ThrowIfNull(result);
        var slip = new Payslip
        {
            Id = Guid.NewGuid(),
            PayrollPeriodId = periodId,
            StaffUserId = staffUserId,
            StaffName = staffName,
            GradeTitle = gradeTitle,
            ContractType = contractType,
            Bonus = adjustments.Bonus,
            Advance = adjustments.Advance,
            Deduction = adjustments.Deduction,
            AdjustmentNote = string.IsNullOrWhiteSpace(adjustments.Note) ? null : adjustments.Note.Trim()
        };
        slip.Apply(result);
        return slip;
    }

    /// <summary>Gets the adjustments to carry into a recalculation.</summary>
    public PayrollAdjustment Adjustments => new(Bonus, Advance, Deduction, AdjustmentNote);

    /// <summary>
    /// Copies the totals and lines of a calculation.
    /// </summary>
    /// <param name="result">The calculation.</param>
    private void Apply(PayslipCalculation result)
    {
        PaidDays = result.PaidDays;
        PremiumMinutes = result.PremiumMinutes;
        Gross = result.Gross;
        EmployeeInsurance = result.EmployeeInsurance;
        TaxableIncome = result.TaxableIncome;
        AssessableIncome = result.AssessableIncome;
        Tax = result.Tax;
        Net = result.Net;
        EmployerCost = result.EmployerCost;
        _lines.Clear();
        _lines.AddRange(result.Lines.Select((l, i) => PayslipLine.Create(Id, i + 1, l)));
    }
}

/// <summary>One line of a payslip.</summary>
public class PayslipLine
{
    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the payslip.</summary>
    public Guid PayslipId { get; private set; }

    /// <summary>Gets the display order.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Gets the stable code, for example BASE or OT_HOLIDAY_NIGHT.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the label printed on the payslip.</summary>
    public string Label { get; private set; } = string.Empty;

    /// <summary>Gets the section.</summary>
    public PayslipLineGroup Group { get; private set; }

    /// <summary>Gets the quantity (days, hours); null when not applicable.</summary>
    public decimal? Quantity { get; private set; }

    /// <summary>Gets the unit rate or percentage; null when not applicable.</summary>
    public decimal? Rate { get; private set; }

    /// <summary>Gets the amount in đồng.</summary>
    public decimal Amount { get; private set; }

    private PayslipLine()
    {
    }

    /// <summary>
    /// Creates a line from a calculated line.
    /// </summary>
    /// <param name="payslipId">The payslip.</param>
    /// <param name="sortOrder">The display order.</param>
    /// <param name="line">The calculated line.</param>
    /// <returns>The line.</returns>
    public static PayslipLine Create(Guid payslipId, int sortOrder, PayslipCalculationLine line) => new()
    {
        Id = Guid.NewGuid(),
        PayslipId = payslipId,
        SortOrder = sortOrder,
        Code = line.Code,
        Label = line.Label,
        Group = line.Group,
        Quantity = line.Quantity,
        Rate = line.Rate,
        Amount = line.Amount
    };
}

/// <summary>Bonus, salary advance and damage deduction a manager enters on a payslip.</summary>
/// <param name="Bonus">Bonus (taxed, not insured).</param>
/// <param name="Advance">Salary advance taken back.</param>
/// <param name="Deduction">Damage compensation (labour code art. 102, at most 30%).</param>
/// <param name="Note">Why.</param>
public sealed record PayrollAdjustment(decimal Bonus, decimal Advance, decimal Deduction, string? Note)
{
    /// <summary>No adjustment.</summary>
    public static readonly PayrollAdjustment None = new(0, 0, 0, null);
}

/// <summary>A calculated payslip line.</summary>
/// <param name="Code">Stable code.</param>
/// <param name="Label">Printed label.</param>
/// <param name="Group">Section.</param>
/// <param name="Quantity">Days or hours.</param>
/// <param name="Rate">Unit rate or percentage.</param>
/// <param name="Amount">Amount in đồng.</param>
public sealed record PayslipCalculationLine(string Code, string Label, PayslipLineGroup Group, decimal? Quantity, decimal? Rate, decimal Amount);

/// <summary>The result of a payslip calculation.</summary>
/// <param name="PaidDays">Days paid at the daily rate.</param>
/// <param name="PremiumMinutes">Minutes paid at premium rates.</param>
/// <param name="Gross">Total income.</param>
/// <param name="InsuranceBase">Social insurance base.</param>
/// <param name="EmployeeInsurance">Employee insurance.</param>
/// <param name="TaxableIncome">Taxable income.</param>
/// <param name="AssessableIncome">Income the rates apply to.</param>
/// <param name="Tax">Personal income tax.</param>
/// <param name="MaxDeduction">Largest damage deduction allowed.</param>
/// <param name="Net">Take-home pay.</param>
/// <param name="EmployerCost">Employer's total cost.</param>
/// <param name="Lines">The payslip lines.</param>
public sealed record PayslipCalculation(
    decimal PaidDays,
    int PremiumMinutes,
    decimal Gross,
    decimal InsuranceBase,
    decimal EmployeeInsurance,
    decimal TaxableIncome,
    decimal AssessableIncome,
    decimal Tax,
    decimal MaxDeduction,
    decimal Net,
    decimal EmployerCost,
    IReadOnlyList<PayslipCalculationLine> Lines);
