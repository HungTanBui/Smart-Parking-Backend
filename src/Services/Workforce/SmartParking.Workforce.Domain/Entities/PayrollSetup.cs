using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

/// <summary>
/// A step of a lot's pay scale (labour code art. 93): job family, level and monthly salary. Each lot's manager owns
/// the lot's scale; the grades without a lot are the starting scale copied to a lot the first time it is used.
/// </summary>
public class PayGrade
{
    /// <summary>Longest code.</summary>
    public const int CodeMaxLength = 30;

    /// <summary>Longest title.</summary>
    public const int TitleMaxLength = 100;

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the lot whose manager owns the grade; null for the starting scale.</summary>
    public Guid? ParkingLotId { get; private set; }

    /// <summary>Gets the code, unique inside the lot, for example STAFF-1.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display title.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Gets the job family.</summary>
    public PayGradeCategory Category { get; private set; }

    /// <summary>Gets the level inside the job family (1 = lowest).</summary>
    public int Level { get; private set; }

    /// <summary>Gets the monthly salary of a full-time contract.</summary>
    public decimal MonthlySalary { get; private set; }

    /// <summary>Gets the monthly position allowance (shift leads, managers).</summary>
    public decimal PositionAllowance { get; private set; }

    /// <summary>Gets whether the grade can be given to people.</summary>
    public bool IsActive { get; private set; }

    private PayGrade()
    {
    }

    /// <summary>
    /// Creates a pay grade.
    /// </summary>
    /// <param name="code">Unique code.</param>
    /// <param name="title">Display title.</param>
    /// <param name="category">Job family.</param>
    /// <param name="level">Level, 1 to 20.</param>
    /// <param name="monthlySalary">Monthly salary, positive.</param>
    /// <param name="positionAllowance">Monthly position allowance, zero or more.</param>
    /// <param name="parkingLotId">The lot that owns the grade; null for the starting scale.</param>
    /// <returns>The grade.</returns>
    /// <exception cref="ArgumentException">A value is out of range, or the lot id is empty.</exception>
    public static PayGrade Create(
        string code, string title, PayGradeCategory category, int level, decimal monthlySalary, decimal positionAllowance, Guid? parkingLotId = null)
    {
        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID cannot be empty.", nameof(parkingLotId));
        }

        var grade = new PayGrade { Id = Guid.NewGuid(), IsActive = true, ParkingLotId = parkingLotId };
        grade.Update(code, title, category, level, monthlySalary, positionAllowance, true);
        return grade;
    }

    /// <summary>
    /// A copy of the grade owned by a lot (how a lot gets its starting scale).
    /// </summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <returns>The new grade, active like this one.</returns>
    /// <exception cref="ArgumentException">The lot id is empty.</exception>
    public PayGrade CopyFor(Guid parkingLotId)
    {
        var copy = Create(Code, Title, Category, Level, MonthlySalary, PositionAllowance, parkingLotId);
        copy.IsActive = IsActive;
        return copy;
    }

    /// <summary>
    /// Changes the grade. People keep their grade; the new salary applies from the next calculation.
    /// </summary>
    /// <param name="code">Unique code.</param>
    /// <param name="title">Display title.</param>
    /// <param name="category">Job family.</param>
    /// <param name="level">Level, 1 to 20.</param>
    /// <param name="monthlySalary">Monthly salary, positive.</param>
    /// <param name="positionAllowance">Monthly position allowance, zero or more.</param>
    /// <param name="isActive">Whether the grade can be given to people.</param>
    /// <exception cref="ArgumentException">A value is out of range.</exception>
    public void Update(string code, string title, PayGradeCategory category, int level, decimal monthlySalary, decimal positionAllowance, bool isActive)
    {
        code = (code ?? string.Empty).Trim().ToUpperInvariant();
        title = (title ?? string.Empty).Trim();
        if (code.Length is 0 or > CodeMaxLength)
        {
            throw new ArgumentException("Grade code must contain 1 to 30 characters.", nameof(code));
        }

        if (title.Length is 0 or > TitleMaxLength)
        {
            throw new ArgumentException("Grade title must contain 1 to 100 characters.", nameof(title));
        }

        if (level is < 1 or > 20)
        {
            throw new ArgumentException("Grade level must be 1 to 20.", nameof(level));
        }

        if (monthlySalary <= 0 || positionAllowance < 0)
        {
            throw new ArgumentException("Salary must be positive and allowance zero or more.", nameof(monthlySalary));
        }

        Code = code;
        Title = title;
        Category = category;
        Level = level;
        MonthlySalary = monthlySalary;
        PositionAllowance = positionAllowance;
        IsActive = isActive;
    }
}

/// <summary>
/// How one person is paid: contract, grade, own allowances and dependants. One profile per person; payslips keep a
/// copy of what they used.
/// </summary>
public class SalaryProfile
{
    /// <summary>Most dependants accepted.</summary>
    public const int MaxDependents = 20;

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the person.</summary>
    public Guid StaffUserId { get; private set; }

    /// <summary>Gets the contract type.</summary>
    public ContractType ContractType { get; private set; }

    /// <summary>Gets the pay grade (monthly salary and position allowance).</summary>
    public Guid PayGradeId { get; private set; }

    /// <summary>Gets the pay grade.</summary>
    public PayGrade PayGrade { get; private set; } = null!;

    /// <summary>Gets the hourly rate of part-time and seasonal contracts; zero otherwise.</summary>
    public decimal HourlyRate { get; private set; }

    /// <summary>Gets the monthly responsibility allowance (insured and taxed).</summary>
    public decimal ResponsibilityAllowance { get; private set; }

    /// <summary>Gets the monthly meal allowance for a full month of work (not insured, tax-free up to a cap).</summary>
    public decimal MealAllowance { get; private set; }

    /// <summary>Gets the number of registered dependants.</summary>
    public int Dependents { get; private set; }

    /// <summary>Gets whether the contract lasts 3 months or more (progressive tax instead of the flat 10%).</summary>
    public bool LongTermContract { get; private set; }

    /// <summary>Gets the first day of work (annual leave grows with seniority).</summary>
    public DateOnly EmploymentStartDate { get; private set; }

    /// <summary>Gets who last changed the profile.</summary>
    public Guid UpdatedBy { get; private set; }

    /// <summary>Gets when the profile last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    private SalaryProfile()
    {
    }

    /// <summary>
    /// Points the profile at the lot's copy of its grade when the lot gets its own scale; the pay does not change,
    /// so who and when last changed the profile stay as they were.
    /// </summary>
    /// <param name="payGradeId">The lot's copy of the grade.</param>
    /// <exception cref="ArgumentException">The grade id is empty.</exception>
    public void MoveToGrade(Guid payGradeId)
    {
        if (payGradeId == Guid.Empty)
        {
            throw new ArgumentException("Pay grade is required.", nameof(payGradeId));
        }

        PayGradeId = payGradeId;
    }

    /// <summary>
    /// Creates a profile.
    /// </summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="values">The pay terms.</param>
    /// <param name="by">Who sets it.</param>
    /// <param name="at">When.</param>
    /// <returns>The profile.</returns>
    public static SalaryProfile Create(Guid staffUserId, SalaryTerms values, Guid by, DateTimeOffset at)
    {
        if (staffUserId == Guid.Empty)
        {
            throw new ArgumentException("Staff user ID is required.", nameof(staffUserId));
        }

        var profile = new SalaryProfile { Id = Guid.NewGuid(), StaffUserId = staffUserId };
        profile.Update(values, by, at);
        return profile;
    }

    /// <summary>
    /// Changes the pay terms.
    /// </summary>
    /// <param name="values">The pay terms.</param>
    /// <param name="by">Who changes them.</param>
    /// <param name="at">When.</param>
    /// <exception cref="ArgumentException">A value is out of range.</exception>
    public void Update(SalaryTerms values, Guid by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.PayGradeId == Guid.Empty)
        {
            throw new ArgumentException("Pay grade is required.", nameof(values));
        }

        var hourly = values.ContractType is ContractType.PartTime or ContractType.Seasonal;
        if (hourly ? values.HourlyRate <= 0 : values.HourlyRate != 0)
        {
            throw new ArgumentException("Only part-time and seasonal contracts have an hourly rate, and it must be positive.", nameof(values));
        }

        if (values.ResponsibilityAllowance < 0 || values.MealAllowance < 0)
        {
            throw new ArgumentException("Allowances cannot be negative.", nameof(values));
        }

        if (values.Dependents is < 0 or > MaxDependents)
        {
            throw new ArgumentException("Dependants must be 0 to 20.", nameof(values));
        }

        ContractType = values.ContractType;
        PayGradeId = values.PayGradeId;
        HourlyRate = values.HourlyRate;
        ResponsibilityAllowance = values.ResponsibilityAllowance;
        MealAllowance = values.MealAllowance;
        Dependents = values.Dependents;
        // Seasonal work is under one month by definition, so never a long-term contract
        LongTermContract = values.ContractType != ContractType.Seasonal && values.LongTermContract;
        EmploymentStartDate = values.EmploymentStartDate;
        UpdatedBy = by;
        UpdatedAt = at.ToUniversalTime();
    }
    /// <summary>
    /// Paid annual leave days of a year (labour code art. 113, 114): 12 days, one more for every 5 full years of work,
    /// and in proportion to the months worked in the first year.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <returns>The days, rounded down to half days.</returns>
    public decimal AnnualLeaveDays(int year)
    {
        var yearStart = new DateOnly(year, 1, 1);
        if (EmploymentStartDate.Year > year)
        {
            return 0;
        }

        var seniorityYears = Math.Max(0, (yearStart.DayNumber - EmploymentStartDate.DayNumber) / 365);
        var full = 12m + seniorityYears / 5;
        if (EmploymentStartDate <= yearStart)
        {
            return full;
        }

        var monthsWorked = 12 - EmploymentStartDate.Month + 1;
        return Math.Floor(full * monthsWorked / 12m * 2) / 2;
    }
}

/// <summary>The pay terms of a salary profile.</summary>
/// <param name="ContractType">Contract type.</param>
/// <param name="PayGradeId">Pay grade.</param>
/// <param name="HourlyRate">Hourly rate (part-time and seasonal only).</param>
/// <param name="ResponsibilityAllowance">Monthly responsibility allowance.</param>
/// <param name="MealAllowance">Monthly meal allowance for a full month.</param>
/// <param name="Dependents">Registered dependants.</param>
/// <param name="LongTermContract">Contract of 3 months or more.</param>
/// <param name="EmploymentStartDate">First day of work.</param>
public sealed record SalaryTerms(
    ContractType ContractType,
    Guid PayGradeId,
    decimal HourlyRate,
    decimal ResponsibilityAllowance,
    decimal MealAllowance,
    int Dependents,
    bool LongTermContract,
    DateOnly EmploymentStartDate);

/// <summary>
/// Pay settings of a parking lot, set by its manager: the minimum-wage region of its address and the weekly rest day.
/// Who changed them last is kept, because a lower region lowers the legal minimum.
/// </summary>
public class LotPayrollSetting
{
    /// <summary>Gets the lot (also the key).</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the minimum-wage region of the lot's address, 1 to 4.</summary>
    public int Region { get; private set; }

    /// <summary>Gets the weekly rest day of the lot's staff.</summary>
    public DayOfWeek WeeklyRestDay { get; private set; }

    /// <summary>Gets who last changed the settings; null for settings made by the system.</summary>
    public Guid? UpdatedBy { get; private set; }

    /// <summary>Gets when the settings last changed; null for settings made by the system.</summary>
    public DateTimeOffset? UpdatedAt { get; private set; }

    private LotPayrollSetting()
    {
    }

    /// <summary>
    /// Creates the settings of a lot.
    /// </summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="region">Region 1 to 4.</param>
    /// <param name="weeklyRestDay">Weekly rest day.</param>
    /// <param name="by">Who sets them; null for the system.</param>
    /// <param name="at">When; required with <paramref name="by"/>.</param>
    /// <returns>The settings.</returns>
    public static LotPayrollSetting Create(Guid parkingLotId, int region, DayOfWeek weeklyRestDay, Guid? by = null, DateTimeOffset? at = null)
    {
        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        var setting = new LotPayrollSetting { ParkingLotId = parkingLotId };
        setting.Update(region, weeklyRestDay, by, at);
        return setting;
    }

    /// <summary>
    /// The settings used for a lot nobody configured: region I, Sunday off.
    /// </summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <returns>Unsaved default settings.</returns>
    public static LotPayrollSetting Default(Guid parkingLotId) => Create(parkingLotId, 1, DayOfWeek.Sunday);

    /// <summary>
    /// Changes the settings.
    /// </summary>
    /// <param name="region">Region 1 to 4.</param>
    /// <param name="weeklyRestDay">Weekly rest day.</param>
    /// <param name="by">Who changes them; null for the system.</param>
    /// <param name="at">When; required with <paramref name="by"/>.</param>
    /// <exception cref="ArgumentException">The region is not 1 to 4, or a person is given without a time.</exception>
    public void Update(int region, DayOfWeek weeklyRestDay, Guid? by = null, DateTimeOffset? at = null)
    {
        if (region is < 1 or > 4)
        {
            throw new ArgumentException("Region must be 1 to 4.", nameof(region));
        }

        if (by != null && at == null)
        {
            throw new ArgumentException("A change by a person needs its time.", nameof(at));
        }

        Region = region;
        WeeklyRestDay = weeklyRestDay;
        if (by != null)
        {
            UpdatedBy = by;
            UpdatedAt = at!.Value.ToUniversalTime();
        }
    }
}

/// <summary>
/// A paid day off: a public holiday of the whole country (labour code art. 112, set by the admin) or an extra paid
/// day off of one lot (set by its manager). Both are paid like a holiday at that lot.
/// </summary>
public class PublicHoliday
{
    /// <summary>Longest name.</summary>
    public const int NameMaxLength = 100;

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the lot of an extra day off; null for a public holiday of the whole country.</summary>
    public Guid? ParkingLotId { get; private set; }

    /// <summary>Gets the date (one per date for the country, one per date for each lot); the first year of a yearly day.</summary>
    public DateOnly Date { get; private set; }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets whether the day comes back on the same day and month every year from <see cref="Date"/> on.</summary>
    public bool RepeatsYearly { get; private set; }

    private PublicHoliday()
    {
    }

    /// <summary>
    /// Lists the dates on which the day off falls inside a range: its own date, or every year from its first year on for
    /// a yearly day.
    /// </summary>
    /// <param name="from">First date of the range.</param>
    /// <param name="to">Last date of the range.</param>
    /// <returns>The dates, in order.</returns>
    public IEnumerable<DateOnly> DatesIn(DateOnly from, DateOnly to)
    {
        if (!RepeatsYearly)
        {
            if (Date >= from && Date <= to)
            {
                yield return Date;
            }

            yield break;
        }

        for (var year = Math.Max(from.Year, Date.Year); year <= to.Year; year++)
        {
            var date = new DateOnly(year, Date.Month, Date.Day);
            if (date >= from && date <= to)
            {
                yield return date;
            }
        }
    }

    /// <summary>
    /// Tells whether this day off and another one would fall on the same date in some year.
    /// </summary>
    /// <param name="date">The date of the other day (its first year when yearly).</param>
    /// <param name="repeatsYearly">Whether the other day repeats every year.</param>
    /// <returns>True when they meet.</returns>
    public bool Overlaps(DateOnly date, bool repeatsYearly)
    {
        if (Date == date)
        {
            return true;
        }

        if (Date.Month != date.Month || Date.Day != date.Day)
        {
            return false;
        }

        return (RepeatsYearly && Date.Year <= date.Year) || (repeatsYearly && date.Year <= Date.Year);
    }

    /// <summary>
    /// Creates a holiday.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <param name="name">The name, 1 to 100 characters.</param>
    /// <param name="parkingLotId">The lot of an extra day off; null for a public holiday.</param>
    /// <param name="repeatsYearly">Whether the day comes back every year from <paramref name="date"/> on.</param>
    /// <returns>The holiday.</returns>
    /// <exception cref="ArgumentException">The name is empty or too long, the lot id is empty, or a yearly day is on 29 February.</exception>
    public static PublicHoliday Create(DateOnly date, string name, Guid? parkingLotId = null, bool repeatsYearly = false)
    {
        name = (name ?? string.Empty).Trim();
        if (name.Length is 0 or > NameMaxLength)
        {
            throw new ArgumentException("Holiday name must contain 1 to 100 characters.", nameof(name));
        }

        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID cannot be empty.", nameof(parkingLotId));
        }

        if (repeatsYearly && date.Month == 2 && date.Day == 29)
        {
            throw new ArgumentException("A yearly day off cannot be on 29 February.", nameof(repeatsYearly));
        }

        return new PublicHoliday { Id = Guid.NewGuid(), Date = date, Name = name, ParkingLotId = parkingLotId, RepeatsYearly = repeatsYearly };
    }
}

/// <summary>A paid day off and the date it falls on (a yearly day falls on one date per year).</summary>
/// <param name="Holiday">The day off.</param>
/// <param name="Date">The date it falls on.</param>
public sealed record HolidayOn(PublicHoliday Holiday, DateOnly Date);
