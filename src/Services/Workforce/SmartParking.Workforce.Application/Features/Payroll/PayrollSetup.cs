using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Payroll;

// ── DTOs ────────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>A statutory rule set.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Values">The figures.</param>
/// <param name="CreatedAt">When it was added.</param>
public sealed record RuleSetDto(Guid Id, PayrollRuleValues Values, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// Maps a rule set.
    /// </summary>
    /// <param name="r">The rule set.</param>
    /// <returns>The DTO.</returns>
    public static RuleSetDto From(PayrollRuleSet r) => new(r.Id, new PayrollRuleValues(
        r.EffectiveFrom, r.Note, r.MinimumWageRegion1, r.MinimumWageRegion2, r.MinimumWageRegion3, r.MinimumWageRegion4,
        r.MinimumHourlyRegion1, r.MinimumHourlyRegion2, r.MinimumHourlyRegion3, r.MinimumHourlyRegion4, r.ReferenceWage,
        r.InsuranceCapMultiplier, r.UnemploymentCapMultiplier, r.EmployeeSocialRate, r.EmployeeHealthRate,
        r.EmployeeUnemploymentRate, r.EmployerSocialRate, r.EmployerHealthRate, r.EmployerUnemploymentRate, r.UnionFeeRate,
        r.PersonalDeduction, r.DependentDeduction, r.TaxBracketLimit1, r.TaxBracketLimit2, r.TaxBracketLimit3,
        r.TaxBracketLimit4, r.TaxRate1, r.TaxRate2, r.TaxRate3, r.TaxRate4, r.TaxRate5, r.FlatTaxRate, r.FlatTaxThreshold,
        r.OvertimeNormalRate, r.OvertimeRestDayRate, r.OvertimeHolidayRate, r.NightPremiumRate, r.NightOvertimeExtraRate,
        r.ProbationRate, r.MealTaxExemptCap), r.CreatedAt);
}

/// <summary>A pay grade.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Code.</param>
/// <param name="Title">Title.</param>
/// <param name="Category">Job family.</param>
/// <param name="Level">Level.</param>
/// <param name="MonthlySalary">Monthly salary.</param>
/// <param name="PositionAllowance">Position allowance.</param>
/// <param name="IsActive">Whether it can be given.</param>
public sealed record PayGradeDto(Guid Id, string Code, string Title, string Category, int Level, decimal MonthlySalary, decimal PositionAllowance, bool IsActive)
{
    /// <summary>
    /// Maps a grade.
    /// </summary>
    /// <param name="g">The grade.</param>
    /// <returns>The DTO.</returns>
    public static PayGradeDto From(PayGrade g) =>
        new(g.Id, g.Code, g.Title, g.Category.ToString(), g.Level, g.MonthlySalary, g.PositionAllowance, g.IsActive);
}

/// <summary>A paid day off.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Date">The date it falls on (yyyy-MM-dd).</param>
/// <param name="Name">The name.</param>
/// <param name="IsLotDay">True for a lot's own day off (its manager can remove it); false for a public holiday.</param>
/// <param name="RepeatsYearly">True when the day comes back every year.</param>
/// <param name="FirstYear">First year of a yearly day; the year of the date otherwise.</param>
public sealed record HolidayDto(Guid Id, string Date, string Name, bool IsLotDay = false, bool RepeatsYearly = false, int FirstYear = 0)
{
    /// <summary>
    /// Maps a day off on its own date.
    /// </summary>
    /// <param name="h">The day off.</param>
    /// <returns>The DTO.</returns>
    public static HolidayDto From(PublicHoliday h) => From(new HolidayOn(h, h.Date));

    /// <summary>
    /// Maps a day off on the date it falls on in a given year.
    /// </summary>
    /// <param name="on">The day off and its date.</param>
    /// <returns>The DTO.</returns>
    public static HolidayDto From(HolidayOn on) =>
        new(on.Holiday.Id, on.Date.ToString("yyyy-MM-dd"), on.Holiday.Name, on.Holiday.ParkingLotId != null, on.Holiday.RepeatsYearly, on.Holiday.Date.Year);
}

/// <summary>Pay settings of a lot.</summary>
/// <param name="ParkingLotId">The lot.</param>
/// <param name="Region">Minimum-wage region 1 to 4.</param>
/// <param name="WeeklyRestDay">Weekly rest day.</param>
/// <param name="IsDefault">True when nobody set them yet (region I, Sunday).</param>
/// <param name="UpdatedBy">Who last changed them; null when set by the system.</param>
/// <param name="UpdatedByName">Their name, when Identity knows it.</param>
/// <param name="UpdatedAt">When they last changed.</param>
public sealed record LotPayrollSettingDto(
    Guid ParkingLotId, int Region, string WeeklyRestDay, bool IsDefault,
    Guid? UpdatedBy = null, string? UpdatedByName = null, DateTimeOffset? UpdatedAt = null)
{
    /// <summary>
    /// Maps settings with the name of who last changed them.
    /// </summary>
    /// <param name="s">The settings.</param>
    /// <param name="isDefault">Whether nobody set them yet.</param>
    /// <param name="directory">Names.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The DTO.</returns>
    public static async Task<LotPayrollSettingDto> FromAsync(LotPayrollSetting s, bool isDefault, IStaffDirectory directory, CancellationToken ct)
    {
        var name = s.UpdatedBy is { } by ? (await directory.FindAsync(by, ct))?.FullName : null;
        return new(s.ParkingLotId, s.Region, s.WeeklyRestDay.ToString(), isDefault, s.UpdatedBy, name, s.UpdatedAt);
    }
}

/// <summary>A salary profile.</summary>
/// <param name="StaffUserId">The person.</param>
/// <param name="FullName">The person's name, when Identity knows it.</param>
/// <param name="ContractType">Contract type.</param>
/// <param name="PayGradeId">Grade.</param>
/// <param name="GradeTitle">Grade title.</param>
/// <param name="MonthlySalary">Grade salary.</param>
/// <param name="HourlyRate">Hourly rate.</param>
/// <param name="ResponsibilityAllowance">Responsibility allowance.</param>
/// <param name="MealAllowance">Meal allowance.</param>
/// <param name="Dependents">Dependants.</param>
/// <param name="LongTermContract">Contract of 3+ months.</param>
/// <param name="EmploymentStartDate">First day of work (yyyy-MM-dd).</param>
/// <param name="UpdatedAt">Last change.</param>
public sealed record SalaryProfileDto(
    Guid StaffUserId,
    string? FullName,
    string ContractType,
    Guid PayGradeId,
    string GradeTitle,
    decimal MonthlySalary,
    decimal HourlyRate,
    decimal ResponsibilityAllowance,
    decimal MealAllowance,
    int Dependents,
    bool LongTermContract,
    string EmploymentStartDate,
    DateTimeOffset UpdatedAt)
{
    /// <summary>
    /// Maps a profile (with its grade loaded).
    /// </summary>
    /// <param name="p">The profile.</param>
    /// <param name="fullName">The person's name.</param>
    /// <returns>The DTO.</returns>
    public static SalaryProfileDto From(SalaryProfile p, string? fullName) => new(
        p.StaffUserId, fullName, p.ContractType.ToString(), p.PayGradeId, p.PayGrade.Title, p.PayGrade.MonthlySalary, p.HourlyRate,
        p.ResponsibilityAllowance, p.MealAllowance, p.Dependents, p.LongTermContract, p.EmploymentStartDate.ToString("yyyy-MM-dd"), p.UpdatedAt);
}

/// <summary>A staff member of a lot and their salary profile, if any.</summary>
/// <param name="StaffUserId">The person.</param>
/// <param name="FullName">The name.</param>
/// <param name="Profile">The profile; null when not set yet.</param>
public sealed record LotStaffPayDto(Guid StaffUserId, string? FullName, SalaryProfileDto? Profile);

// ── Rule sets ───────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Lists the rule sets, newest first.</summary>
public sealed record GetRuleSetsQuery : IRequest<IReadOnlyList<RuleSetDto>>;

/// <summary>Handles <see cref="GetRuleSetsQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetRuleSetsHandler(IPayrollRepository payroll) : IRequestHandler<GetRuleSetsQuery, IReadOnlyList<RuleSetDto>>
{
    /// <summary>
    /// Lists the rule sets.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rule sets.</returns>
    public async Task<IReadOnlyList<RuleSetDto>> Handle(GetRuleSetsQuery request, CancellationToken cancellationToken) =>
        (await payroll.GetRuleSetsAsync(cancellationToken)).Select(RuleSetDto.From).ToList();
}

/// <summary>Adds a rule set when the law changes (existing ones are never edited).</summary>
/// <param name="Values">The figures.</param>
public sealed record AddRuleSetCommand(PayrollRuleValues Values) : IRequest<RuleSetDto>;

/// <summary>Handles <see cref="AddRuleSetCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class AddRuleSetHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork, TimeProvider time) : IRequestHandler<AddRuleSetCommand, RuleSetDto>
{
    /// <summary>
    /// Adds the rule set after checking its date is free and its figures are lawful.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new rule set.</returns>
    /// <exception cref="ConflictException">A rule set already starts that day.</exception>
    /// <exception cref="BusinessRuleException">A figure is out of range.</exception>
    public async Task<RuleSetDto> Handle(AddRuleSetCommand request, CancellationToken cancellationToken)
    {
        if (await payroll.RuleSetStartsOnAsync(request.Values.EffectiveFrom, cancellationToken))
        {
            throw new ConflictException(PayrollMessages.RuleSetExists, PayrollMessages.RuleSetExistsCode);
        }

        PayrollRuleSet ruleSet;
        try
        {
            ruleSet = PayrollRuleSet.Create(request.Values, time.GetUtcNow());
        }
        catch (ArgumentException ex)
        {
            // The rule set has 40 figures with legal minimums; the entity is their single place of truth
            throw new BusinessRuleException($"Tham số luật không hợp lệ: {ex.ParamName}.", "PAYROLL_RULES_INVALID");
        }

        payroll.Add(ruleSet);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RuleSetDto.From(ruleSet);
    }
}

/// <summary>Validates <see cref="AddRuleSetCommand"/>.</summary>
public sealed class AddRuleSetValidator : AbstractValidator<AddRuleSetCommand>
{
    /// <summary>Initializes the rules.</summary>
    public AddRuleSetValidator()
    {
        RuleFor(x => x.Values).NotNull();
    }
}

// ── Grades ──────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Gives a lot its own pay scale the first time its manager uses it: copies the starting scale (the grades without a
/// lot) and moves the lot's staff profiles onto the copies, so each lot can then change its scale on its own.
/// </summary>
public static class LotPayScale
{
    /// <summary>
    /// Copies the starting scale to the lot unless the lot already has grades.
    /// </summary>
    /// <param name="payroll">Payroll storage.</param>
    /// <param name="lots">Parking service (the lot's staff).</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the lot has its scale.</returns>
    public static async Task EnsureAsync(IPayrollRepository payroll, IParkingLotGateway lots, IUnitOfWork unitOfWork, Guid lotId, CancellationToken ct)
    {
        if (await payroll.LotHasGradesAsync(lotId, ct))
        {
            return;
        }

        var starting = await payroll.GetGradesAsync(null, includeInactive: true, ct);
        if (starting.Count == 0)
        {
            return;
        }

        var copies = starting.ToDictionary(g => g.Id, g => g.CopyFor(lotId));
        foreach (var copy in copies.Values)
        {
            payroll.Add(copy);
        }

        var staffIds = (await lots.GetActiveAssignmentsByLotIdAsync(lotId, ct)).Select(a => a.StaffUserId).Distinct().ToList();
        foreach (var profile in await payroll.GetProfilesAsync(staffIds, ct))
        {
            if (profile.PayGrade.ParkingLotId == null && copies.TryGetValue(profile.PayGradeId, out var copy))
            {
                profile.MoveToGrade(copy.Id);
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
    }
}

/// <summary>Lists a lot's pay grades.</summary>
/// <param name="LotId">The manager's lot.</param>
/// <param name="IncludeInactive">Whether to include inactive grades.</param>
public sealed record GetPayGradesQuery(Guid LotId, bool IncludeInactive) : IRequest<IReadOnlyList<PayGradeDto>>;

/// <summary>Handles <see cref="GetPayGradesQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="lots">Parking service.</param>
/// <param name="unitOfWork">Unit of work.</param>
public sealed class GetPayGradesHandler(IPayrollRepository payroll, IParkingLotGateway lots, IUnitOfWork unitOfWork)
    : IRequestHandler<GetPayGradesQuery, IReadOnlyList<PayGradeDto>>
{
    /// <summary>
    /// Lists the lot's grades by job family and level, giving the lot its starting scale first if it has none.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The grades.</returns>
    public async Task<IReadOnlyList<PayGradeDto>> Handle(GetPayGradesQuery request, CancellationToken cancellationToken)
    {
        await LotPayScale.EnsureAsync(payroll, lots, unitOfWork, request.LotId, cancellationToken);
        return (await payroll.GetGradesAsync(request.LotId, request.IncludeInactive, cancellationToken)).Select(PayGradeDto.From).ToList();
    }
}

/// <summary>The lot's manager creates (no id) or updates a grade of the lot's scale.</summary>
/// <param name="LotId">The manager's lot.</param>
/// <param name="Id">The grade to update; null to create.</param>
/// <param name="Code">Code.</param>
/// <param name="Title">Title.</param>
/// <param name="Category">Job family.</param>
/// <param name="Level">Level 1 to 20.</param>
/// <param name="MonthlySalary">Monthly salary.</param>
/// <param name="PositionAllowance">Position allowance.</param>
/// <param name="IsActive">Whether it can be given.</param>
public sealed record SavePayGradeCommand(
    Guid LotId,
    Guid? Id,
    string Code,
    string Title,
    PayGradeCategory Category,
    int Level,
    decimal MonthlySalary,
    decimal PositionAllowance,
    bool IsActive) : IRequest<PayGradeDto>;

/// <summary>Validates <see cref="SavePayGradeCommand"/> with the same limits as the entity.</summary>
public sealed class SavePayGradeValidator : AbstractValidator<SavePayGradeCommand>
{
    /// <summary>Initializes the rules.</summary>
    public SavePayGradeValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Must(c => c.Trim().Length <= PayGrade.CodeMaxLength).WithMessage("Mã bậc lương tối đa 30 ký tự.");
        RuleFor(x => x.Title).NotEmpty().Must(t => t.Trim().Length <= PayGrade.TitleMaxLength).WithMessage("Tên bậc lương tối đa 100 ký tự.");
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Level).InclusiveBetween(1, 20);
        RuleFor(x => x.MonthlySalary).GreaterThan(0);
        RuleFor(x => x.PositionAllowance).GreaterThanOrEqualTo(0);
    }
}

/// <summary>Handles <see cref="SavePayGradeCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="lots">Parking service.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock (the rule set in force).</param>
public sealed class SavePayGradeHandler(IPayrollRepository payroll, IParkingLotGateway lots, IUnitOfWork unitOfWork, TimeProvider time)
    : IRequestHandler<SavePayGradeCommand, PayGradeDto>
{
    /// <summary>
    /// Creates or updates the grade: the code stays unique in the lot, and an active grade pays at least the minimum
    /// wage of the lot's region.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved grade.</returns>
    /// <exception cref="NotFoundException">The grade to update is not one of the lot's, or no rule set is in force.</exception>
    /// <exception cref="ConflictException">The code is taken in the lot (400).</exception>
    /// <exception cref="BusinessRuleException">An active grade pays under the lot's minimum wage.</exception>
    public async Task<PayGradeDto> Handle(SavePayGradeCommand request, CancellationToken cancellationToken)
    {
        await LotPayScale.EnsureAsync(payroll, lots, unitOfWork, request.LotId, cancellationToken);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await payroll.GradeCodeTakenAsync(request.LotId, code, request.Id, cancellationToken))
        {
            throw new ConflictException(PayrollMessages.GradeCodeTaken, PayrollMessages.GradeCodeTakenCode);
        }

        if (request.IsActive)
        {
            var region = (await payroll.GetLotSettingAsync(request.LotId, cancellationToken))?.Region ?? 1;
            var rules = await payroll.GetRuleSetInForceAsync(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken)
                ?? throw new NotFoundException(PayrollMessages.RuleSetNotFoundCode, null, PayrollMessages.RuleSetNotFound);
            if (request.MonthlySalary < rules.MinimumWage(region))
            {
                throw new BusinessRuleException(PayrollMessages.BelowMinimumWage, PayrollMessages.BelowMinimumWageCode);
            }
        }

        PayGrade grade;
        if (request.Id is { } id)
        {
            grade = await payroll.GetGradeAsync(id, cancellationToken) is { } found && found.ParkingLotId == request.LotId
                ? found
                : throw new NotFoundException(PayrollMessages.GradeNotFoundCode, "id", PayrollMessages.GradeNotFound);
            grade.Update(code, request.Title, request.Category, request.Level, request.MonthlySalary, request.PositionAllowance, request.IsActive);
        }
        else
        {
            grade = PayGrade.Create(code, request.Title, request.Category, request.Level, request.MonthlySalary, request.PositionAllowance, request.LotId);
            if (!request.IsActive)
            {
                grade.Update(code, request.Title, request.Category, request.Level, request.MonthlySalary, request.PositionAllowance, false);
            }

            payroll.Add(grade);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PayGradeDto.From(grade);
    }
}

// ── Holidays ────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Lists the paid days off of a year: the public holidays, plus a lot's own days off when a lot is given.</summary>
/// <param name="Year">The year.</param>
/// <param name="LotId">The manager's lot; null (admin) for public holidays only.</param>
public sealed record GetHolidaysQuery(int Year, Guid? LotId = null) : IRequest<IReadOnlyList<HolidayDto>>;

/// <summary>Handles <see cref="GetHolidaysQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetHolidaysHandler(IPayrollRepository payroll) : IRequestHandler<GetHolidaysQuery, IReadOnlyList<HolidayDto>>
{
    /// <summary>
    /// Lists the days off by date.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The days off.</returns>
    public async Task<IReadOnlyList<HolidayDto>> Handle(GetHolidaysQuery request, CancellationToken cancellationToken) =>
        (await payroll.GetHolidaysAsync(new DateOnly(request.Year, 1, 1), new DateOnly(request.Year, 12, 31), request.LotId, cancellationToken))
        .Select(on => HolidayDto.From(on)).ToList();
}

/// <summary>Validates <see cref="GetHolidaysQuery"/>.</summary>
public sealed class GetHolidaysValidator : AbstractValidator<GetHolidaysQuery>
{
    /// <summary>Initializes the rules.</summary>
    public GetHolidaysValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
    }
}

/// <summary>
/// Adds a public holiday (admin: for example the government's yearly Tết schedule or a make-up day) or an extra
/// paid day off of one lot (its manager).
/// </summary>
/// <param name="Date">The date.</param>
/// <param name="Name">The name.</param>
/// <param name="LotId">The manager's lot for an own day off; null (admin) for a public holiday.</param>
/// <param name="RepeatsYearly">True when the day comes back every year from <paramref name="Date"/> on (for example 30/4, or a lot's founding day).</param>
public sealed record AddHolidayCommand(DateOnly Date, string Name, Guid? LotId = null, bool RepeatsYearly = false) : IRequest<HolidayDto>;

/// <summary>Validates <see cref="AddHolidayCommand"/>.</summary>
public sealed class AddHolidayValidator : AbstractValidator<AddHolidayCommand>
{
    /// <summary>Initializes the rules.</summary>
    public AddHolidayValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Must(n => n.Trim().Length <= PublicHoliday.NameMaxLength).WithMessage("Tên ngày lễ tối đa 100 ký tự.");
        RuleFor(x => x.Date).Must(d => d.Month != 2 || d.Day != 29).When(x => x.RepeatsYearly).WithMessage(PayrollMessages.YearlyLeapDay);
    }
}

/// <summary>Handles <see cref="AddHolidayCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="unitOfWork">Unit of work.</param>
public sealed class AddHolidayHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork) : IRequestHandler<AddHolidayCommand, HolidayDto>
{
    /// <summary>
    /// Adds the day off; it cannot fall, in any year, on a public holiday or on one of the lot's days off.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The day off.</returns>
    /// <exception cref="ConflictException">The date is already a day off (400).</exception>
    public async Task<HolidayDto> Handle(AddHolidayCommand request, CancellationToken cancellationToken)
    {
        if (await payroll.HolidayExistsAsync(request.Date, request.RepeatsYearly, request.LotId, cancellationToken))
        {
            throw new ConflictException(PayrollMessages.HolidayExists, PayrollMessages.HolidayExistsCode);
        }

        var holiday = PublicHoliday.Create(request.Date, request.Name, request.LotId, request.RepeatsYearly);
        payroll.Add(holiday);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return HolidayDto.From(holiday);
    }
}

/// <summary>Deletes a day off (periods already computed keep their payslips).</summary>
/// <param name="Id">The day off.</param>
/// <param name="LotId">The manager's lot (only its own days off); null (admin) for public holidays only.</param>
public sealed record DeleteHolidayCommand(Guid Id, Guid? LotId = null) : IRequest;

/// <summary>Handles <see cref="DeleteHolidayCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="unitOfWork">Unit of work.</param>
public sealed class DeleteHolidayHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork) : IRequestHandler<DeleteHolidayCommand>
{
    /// <summary>
    /// Deletes the day off when the caller owns it: a manager never removes a public holiday or another lot's day.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    /// <exception cref="NotFoundException">No such day off for the caller.</exception>
    public async Task Handle(DeleteHolidayCommand request, CancellationToken cancellationToken)
    {
        var holiday = await payroll.GetHolidayAsync(request.Id, cancellationToken) is { } found && found.ParkingLotId == request.LotId
            ? found
            : throw new NotFoundException(PayrollMessages.HolidayNotFoundCode, "id", PayrollMessages.HolidayNotFound);
        payroll.Remove(holiday);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

// ── Lot settings ────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Gets the pay settings of a lot (the defaults when never set).</summary>
/// <param name="LotId">The lot.</param>
public sealed record GetLotPayrollSettingQuery(Guid LotId) : IRequest<LotPayrollSettingDto>;

/// <summary>Handles <see cref="GetLotPayrollSettingQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="directory">Names (who changed the settings).</param>
public sealed class GetLotPayrollSettingHandler(IPayrollRepository payroll, IStaffDirectory directory) : IRequestHandler<GetLotPayrollSettingQuery, LotPayrollSettingDto>
{
    /// <summary>
    /// Gets the settings and who last changed them.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings.</returns>
    public async Task<LotPayrollSettingDto> Handle(GetLotPayrollSettingQuery request, CancellationToken cancellationToken)
    {
        var saved = await payroll.GetLotSettingAsync(request.LotId, cancellationToken);
        return await LotPayrollSettingDto.FromAsync(saved ?? LotPayrollSetting.Default(request.LotId), saved == null, directory, cancellationToken);
    }
}

/// <summary>The lot's manager sets the minimum-wage region and weekly rest day of the lot.</summary>
/// <param name="LotId">The manager's lot.</param>
/// <param name="Region">Region 1 to 4.</param>
/// <param name="WeeklyRestDay">Weekly rest day.</param>
/// <param name="ByUserId">The manager.</param>
public sealed record SaveLotPayrollSettingCommand(Guid LotId, int Region, DayOfWeek WeeklyRestDay, Guid ByUserId) : IRequest<LotPayrollSettingDto>;

/// <summary>Validates <see cref="SaveLotPayrollSettingCommand"/>.</summary>
public sealed class SaveLotPayrollSettingValidator : AbstractValidator<SaveLotPayrollSettingCommand>
{
    /// <summary>Initializes the rules.</summary>
    public SaveLotPayrollSettingValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.Region).InclusiveBetween(1, 4);
        RuleFor(x => x.WeeklyRestDay).IsInEnum();
    }
}

/// <summary>Handles <see cref="SaveLotPayrollSettingCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="lots">Parking service (the lot must exist).</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class SaveLotPayrollSettingHandler(
    IPayrollRepository payroll, IParkingLotGateway lots, IStaffDirectory directory, IUnitOfWork unitOfWork, TimeProvider time)
    : IRequestHandler<SaveLotPayrollSettingCommand, LotPayrollSettingDto>
{
    /// <summary>
    /// Creates or updates the settings of an existing lot and records who changed them.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="NotFoundException">The lot does not exist.</exception>
    public async Task<LotPayrollSettingDto> Handle(SaveLotPayrollSettingCommand request, CancellationToken cancellationToken)
    {
        _ = await lots.GetSummaryAsync(request.LotId, cancellationToken)
            ?? throw new NotFoundException(null, "lotId", Shifts.ShiftMessages.LotNotFound);
        var now = time.GetUtcNow();
        var setting = await payroll.GetLotSettingAsync(request.LotId, cancellationToken);
        if (setting == null)
        {
            setting = LotPayrollSetting.Create(request.LotId, request.Region, request.WeeklyRestDay, request.ByUserId, now);
            payroll.Add(setting);
        }
        else
        {
            setting.Update(request.Region, request.WeeklyRestDay, request.ByUserId, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await LotPayrollSettingDto.FromAsync(setting, false, directory, cancellationToken);
    }
}

// ── Salary profiles ─────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Lists the staff on duty at a lot with their salary profiles.</summary>
/// <param name="LotId">The lot.</param>
public sealed record GetLotStaffPayQuery(Guid LotId) : IRequest<IReadOnlyList<LotStaffPayDto>>;

/// <summary>Handles <see cref="GetLotStaffPayQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="lots">Parking service (who is on duty).</param>
/// <param name="directory">Staff names.</param>
/// <param name="unitOfWork">Unit of work (the lot's scale is created on first use).</param>
public sealed class GetLotStaffPayHandler(IPayrollRepository payroll, IParkingLotGateway lots, IStaffDirectory directory, IUnitOfWork unitOfWork)
    : IRequestHandler<GetLotStaffPayQuery, IReadOnlyList<LotStaffPayDto>>
{
    /// <summary>
    /// Lists the lot's staff by name, with their profile or none; the lot gets its own scale first, so every profile
    /// shows one of the lot's grades.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The staff.</returns>
    public async Task<IReadOnlyList<LotStaffPayDto>> Handle(GetLotStaffPayQuery request, CancellationToken cancellationToken)
    {
        await LotPayScale.EnsureAsync(payroll, lots, unitOfWork, request.LotId, cancellationToken);
        var staffIds = (await lots.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken)).Select(a => a.StaffUserId).Distinct().ToList();
        var profiles = (await payroll.GetProfilesAsync(staffIds, cancellationToken)).ToDictionary(p => p.StaffUserId);
        var names = (await directory.GetByIdsAsync(staffIds, cancellationToken)).Found;
        return staffIds
            .Select(id =>
            {
                var name = names.TryGetValue(id, out var info) ? info.FullName : null;
                return new LotStaffPayDto(id, name, profiles.TryGetValue(id, out var p) ? SalaryProfileDto.From(p, name) : null);
            })
            .OrderBy(x => x.FullName == null).ThenBy(x => x.FullName, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.StaffUserId)
            .ToList();
    }
}

/// <summary>
/// The lot's manager sets the salary profile of a staff member on duty at the lot.
/// </summary>
/// <param name="LotId">The manager's lot.</param>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="Terms">The pay terms.</param>
/// <param name="ByUserId">The manager.</param>
public sealed record SaveSalaryProfileCommand(Guid LotId, Guid StaffUserId, SalaryTerms Terms, Guid ByUserId) : IRequest<SalaryProfileDto>;

/// <summary>Validates <see cref="SaveSalaryProfileCommand"/> with the same limits as the entity.</summary>
public sealed class SaveSalaryProfileValidator : AbstractValidator<SaveSalaryProfileCommand>
{
    /// <summary>Initializes the rules.</summary>
    public SaveSalaryProfileValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
        RuleFor(x => x.Terms).NotNull();
        RuleFor(x => x.Terms.ContractType).IsInEnum();
        RuleFor(x => x.Terms.PayGradeId).NotEmpty();
        RuleFor(x => x.Terms.HourlyRate)
            .GreaterThan(0).When(x => x.Terms.ContractType is ContractType.PartTime or ContractType.Seasonal)
            .WithMessage("Hợp đồng theo giờ cần đơn giá giờ.");
        RuleFor(x => x.Terms.HourlyRate)
            .Equal(0).When(x => x.Terms.ContractType is ContractType.FullTime or ContractType.Probation)
            .WithMessage("Hợp đồng theo tháng không có đơn giá giờ.");
        RuleFor(x => x.Terms.ResponsibilityAllowance).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Terms.MealAllowance).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Terms.Dependents).InclusiveBetween(0, SalaryProfile.MaxDependents);
    }
}

/// <summary>Handles <see cref="SaveSalaryProfileCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="lots">Parking service (who is on duty).</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class SaveSalaryProfileHandler(
    IPayrollRepository payroll,
    IParkingLotGateway lots,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<SaveSalaryProfileCommand, SalaryProfileDto>
{
    /// <summary>
    /// Checks the grade is an active grade of the lot's scale, the person is on the lot and paid at least the lot's
    /// minimum wage, then creates or updates the profile.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="BusinessRuleException">Not on the manager's lot, or under the minimum wage.</exception>
    /// <exception cref="NotFoundException">The grade is not an active grade of the lot.</exception>
    public async Task<SalaryProfileDto> Handle(SaveSalaryProfileCommand request, CancellationToken cancellationToken)
    {
        await LotPayScale.EnsureAsync(payroll, lots, unitOfWork, request.LotId, cancellationToken);
        var grade = await payroll.GetGradeAsync(request.Terms.PayGradeId, cancellationToken);
        if (grade is not { IsActive: true } || grade.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(PayrollMessages.GradeNotFoundCode, "payGradeId", PayrollMessages.GradeNotFound);
        }

        var onLot = (await lots.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken)).Any(a => a.StaffUserId == request.StaffUserId);
        if (!onLot)
        {
            throw new BusinessRuleException(PayrollMessages.StaffNotOnLot, PayrollMessages.StaffNotOnLotCode);
        }

        var region = (await payroll.GetLotSettingAsync(request.LotId, cancellationToken))?.Region ?? 1;

        var rules = await payroll.GetRuleSetInForceAsync(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken)
            ?? throw new NotFoundException(PayrollMessages.RuleSetNotFoundCode, null, PayrollMessages.RuleSetNotFound);
        var hourly = request.Terms.ContractType is ContractType.PartTime or ContractType.Seasonal;
        if (hourly ? request.Terms.HourlyRate < rules.MinimumHourly(region) : grade.MonthlySalary < rules.MinimumWage(region))
        {
            throw new BusinessRuleException(PayrollMessages.BelowMinimumWage, PayrollMessages.BelowMinimumWageCode);
        }

        var profile = await payroll.GetProfileAsync(request.StaffUserId, cancellationToken);
        var now = time.GetUtcNow();
        if (profile == null)
        {
            profile = SalaryProfile.Create(request.StaffUserId, request.Terms, request.ByUserId, now);
            payroll.Add(profile);
        }
        else
        {
            profile.Update(request.Terms, request.ByUserId, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        // The grade loaded above is tracked, so EF Core has already linked it to the profile
        var name = (await directory.FindAsync(request.StaffUserId, cancellationToken))?.FullName;
        return SalaryProfileDto.From(profile, name);
    }
}
