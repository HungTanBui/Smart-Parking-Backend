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

/// <summary>A public holiday.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Date">The date (yyyy-MM-dd).</param>
/// <param name="Name">The name.</param>
public sealed record HolidayDto(Guid Id, string Date, string Name);

/// <summary>Pay settings of a lot.</summary>
/// <param name="ParkingLotId">The lot.</param>
/// <param name="Region">Minimum-wage region 1 to 4.</param>
/// <param name="WeeklyRestDay">Weekly rest day.</param>
/// <param name="IsDefault">True when nobody set them yet (region I, Sunday).</param>
public sealed record LotPayrollSettingDto(Guid ParkingLotId, int Region, string WeeklyRestDay, bool IsDefault);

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

/// <summary>Lists the pay grades.</summary>
/// <param name="IncludeInactive">Whether to include inactive grades.</param>
public sealed record GetPayGradesQuery(bool IncludeInactive) : IRequest<IReadOnlyList<PayGradeDto>>;

/// <summary>Handles <see cref="GetPayGradesQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetPayGradesHandler(IPayrollRepository payroll) : IRequestHandler<GetPayGradesQuery, IReadOnlyList<PayGradeDto>>
{
    /// <summary>
    /// Lists the grades by job family and level.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The grades.</returns>
    public async Task<IReadOnlyList<PayGradeDto>> Handle(GetPayGradesQuery request, CancellationToken cancellationToken) =>
        (await payroll.GetGradesAsync(request.IncludeInactive, cancellationToken)).Select(PayGradeDto.From).ToList();
}

/// <summary>Creates (no id) or updates a pay grade.</summary>
/// <param name="Id">The grade to update; null to create.</param>
/// <param name="Code">Code.</param>
/// <param name="Title">Title.</param>
/// <param name="Category">Job family.</param>
/// <param name="Level">Level 1 to 20.</param>
/// <param name="MonthlySalary">Monthly salary.</param>
/// <param name="PositionAllowance">Position allowance.</param>
/// <param name="IsActive">Whether it can be given.</param>
public sealed record SavePayGradeCommand(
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
/// <param name="unitOfWork">Unit of work.</param>
public sealed class SavePayGradeHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork) : IRequestHandler<SavePayGradeCommand, PayGradeDto>
{
    /// <summary>
    /// Creates or updates the grade; the code must stay unique.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved grade.</returns>
    /// <exception cref="NotFoundException">The grade to update does not exist.</exception>
    /// <exception cref="ConflictException">The code is taken.</exception>
    public async Task<PayGradeDto> Handle(SavePayGradeCommand request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await payroll.GradeCodeTakenAsync(code, request.Id, cancellationToken))
        {
            throw new ConflictException(PayrollMessages.GradeCodeTaken, PayrollMessages.GradeCodeTakenCode);
        }

        PayGrade grade;
        if (request.Id is { } id)
        {
            grade = await payroll.GetGradeAsync(id, cancellationToken)
                ?? throw new NotFoundException(PayrollMessages.GradeNotFoundCode, "id", PayrollMessages.GradeNotFound);
            grade.Update(code, request.Title, request.Category, request.Level, request.MonthlySalary, request.PositionAllowance, request.IsActive);
        }
        else
        {
            grade = PayGrade.Create(code, request.Title, request.Category, request.Level, request.MonthlySalary, request.PositionAllowance);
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

/// <summary>Lists the holidays of a year.</summary>
/// <param name="Year">The year.</param>
public sealed record GetHolidaysQuery(int Year) : IRequest<IReadOnlyList<HolidayDto>>;

/// <summary>Handles <see cref="GetHolidaysQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetHolidaysHandler(IPayrollRepository payroll) : IRequestHandler<GetHolidaysQuery, IReadOnlyList<HolidayDto>>
{
    /// <summary>
    /// Lists the holidays by date.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The holidays.</returns>
    public async Task<IReadOnlyList<HolidayDto>> Handle(GetHolidaysQuery request, CancellationToken cancellationToken) =>
        (await payroll.GetHolidaysAsync(new DateOnly(request.Year, 1, 1), new DateOnly(request.Year, 12, 31), cancellationToken))
        .Select(h => new HolidayDto(h.Id, h.Date.ToString("yyyy-MM-dd"), h.Name)).ToList();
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

/// <summary>Adds a public holiday (for example the government's yearly Tết schedule or a make-up day).</summary>
/// <param name="Date">The date.</param>
/// <param name="Name">The name.</param>
public sealed record AddHolidayCommand(DateOnly Date, string Name) : IRequest<HolidayDto>;

/// <summary>Validates <see cref="AddHolidayCommand"/>.</summary>
public sealed class AddHolidayValidator : AbstractValidator<AddHolidayCommand>
{
    /// <summary>Initializes the rules.</summary>
    public AddHolidayValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Must(n => n.Trim().Length <= PublicHoliday.NameMaxLength).WithMessage("Tên ngày lễ tối đa 100 ký tự.");
    }
}

/// <summary>Handles <see cref="AddHolidayCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="unitOfWork">Unit of work.</param>
public sealed class AddHolidayHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork) : IRequestHandler<AddHolidayCommand, HolidayDto>
{
    /// <summary>
    /// Adds the holiday; one per date.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The holiday.</returns>
    /// <exception cref="ConflictException">The date is already a holiday.</exception>
    public async Task<HolidayDto> Handle(AddHolidayCommand request, CancellationToken cancellationToken)
    {
        if (await payroll.HolidayExistsAsync(request.Date, cancellationToken))
        {
            throw new ConflictException(PayrollMessages.HolidayExists, PayrollMessages.HolidayExistsCode);
        }

        var holiday = PublicHoliday.Create(request.Date, request.Name);
        payroll.Add(holiday);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new HolidayDto(holiday.Id, holiday.Date.ToString("yyyy-MM-dd"), holiday.Name);
    }
}

/// <summary>Deletes a public holiday (periods already computed keep their payslips).</summary>
/// <param name="Id">The holiday.</param>
public sealed record DeleteHolidayCommand(Guid Id) : IRequest;

/// <summary>Handles <see cref="DeleteHolidayCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="unitOfWork">Unit of work.</param>
public sealed class DeleteHolidayHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork) : IRequestHandler<DeleteHolidayCommand>
{
    /// <summary>
    /// Deletes the holiday.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    /// <exception cref="NotFoundException">The holiday does not exist.</exception>
    public async Task Handle(DeleteHolidayCommand request, CancellationToken cancellationToken)
    {
        var holiday = await payroll.GetHolidayAsync(request.Id, cancellationToken)
            ?? throw new NotFoundException(PayrollMessages.HolidayNotFoundCode, "id", PayrollMessages.HolidayNotFound);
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
public sealed class GetLotPayrollSettingHandler(IPayrollRepository payroll) : IRequestHandler<GetLotPayrollSettingQuery, LotPayrollSettingDto>
{
    /// <summary>
    /// Gets the settings.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings.</returns>
    public async Task<LotPayrollSettingDto> Handle(GetLotPayrollSettingQuery request, CancellationToken cancellationToken)
    {
        var saved = await payroll.GetLotSettingAsync(request.LotId, cancellationToken);
        var s = saved ?? LotPayrollSetting.Default(request.LotId);
        return new LotPayrollSettingDto(s.ParkingLotId, s.Region, s.WeeklyRestDay.ToString(), saved == null);
    }
}

/// <summary>Sets the minimum-wage region and weekly rest day of a lot.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="Region">Region 1 to 4.</param>
/// <param name="WeeklyRestDay">Weekly rest day.</param>
public sealed record SaveLotPayrollSettingCommand(Guid LotId, int Region, DayOfWeek WeeklyRestDay) : IRequest<LotPayrollSettingDto>;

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
/// <param name="unitOfWork">Unit of work.</param>
public sealed class SaveLotPayrollSettingHandler(IPayrollRepository payroll, IParkingLotGateway lots, IUnitOfWork unitOfWork)
    : IRequestHandler<SaveLotPayrollSettingCommand, LotPayrollSettingDto>
{
    /// <summary>
    /// Creates or updates the settings of an existing lot.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="NotFoundException">The lot does not exist.</exception>
    public async Task<LotPayrollSettingDto> Handle(SaveLotPayrollSettingCommand request, CancellationToken cancellationToken)
    {
        _ = await lots.GetSummaryAsync(request.LotId, cancellationToken)
            ?? throw new NotFoundException(null, "lotId", Shifts.ShiftMessages.LotNotFound);
        var setting = await payroll.GetLotSettingAsync(request.LotId, cancellationToken);
        if (setting == null)
        {
            setting = LotPayrollSetting.Create(request.LotId, request.Region, request.WeeklyRestDay);
            payroll.Add(setting);
        }
        else
        {
            setting.Update(request.Region, request.WeeklyRestDay);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new LotPayrollSettingDto(setting.ParkingLotId, setting.Region, setting.WeeklyRestDay.ToString(), false);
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
public sealed class GetLotStaffPayHandler(IPayrollRepository payroll, IParkingLotGateway lots, IStaffDirectory directory)
    : IRequestHandler<GetLotStaffPayQuery, IReadOnlyList<LotStaffPayDto>>
{
    /// <summary>
    /// Lists the lot's staff by name, with their profile or none.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The staff.</returns>
    public async Task<IReadOnlyList<LotStaffPayDto>> Handle(GetLotStaffPayQuery request, CancellationToken cancellationToken)
    {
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

/// <summary>Lists the profiles on a manager grade (paid by the admin).</summary>
public sealed record GetManagerProfilesQuery : IRequest<IReadOnlyList<SalaryProfileDto>>;

/// <summary>Handles <see cref="GetManagerProfilesQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="directory">Names.</param>
public sealed class GetManagerProfilesHandler(IPayrollRepository payroll, IStaffDirectory directory)
    : IRequestHandler<GetManagerProfilesQuery, IReadOnlyList<SalaryProfileDto>>
{
    /// <summary>
    /// Lists the managers' profiles by name.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The profiles.</returns>
    public async Task<IReadOnlyList<SalaryProfileDto>> Handle(GetManagerProfilesQuery request, CancellationToken cancellationToken)
    {
        var profiles = await payroll.GetProfilesByCategoryAsync(PayGradeCategory.Manager, cancellationToken);
        var names = (await directory.GetByIdsAsync(profiles.Select(p => p.StaffUserId).ToList(), cancellationToken)).Found;
        return profiles
            .Select(p => SalaryProfileDto.From(p, names.TryGetValue(p.StaffUserId, out var n) ? n.FullName : null))
            .OrderBy(x => x.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}

/// <summary>
/// Sets a person's salary profile. With a lot, a manager sets it for staff on duty at their lot (not on a manager
/// grade); without, an admin sets anyone's (managers included).
/// </summary>
/// <param name="LotId">The manager's lot; null for the admin.</param>
/// <param name="StaffUserId">The person.</param>
/// <param name="Terms">The pay terms.</param>
/// <param name="ByUserId">Who sets it.</param>
public sealed record SaveSalaryProfileCommand(Guid? LotId, Guid StaffUserId, SalaryTerms Terms, Guid ByUserId) : IRequest<SalaryProfileDto>;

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
    /// Checks who may set it and the minimum wage, then creates or updates the profile.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="BusinessRuleException">Not on the manager's lot, a manager grade, or under the minimum wage.</exception>
    /// <exception cref="NotFoundException">The grade does not exist or is inactive.</exception>
    public async Task<SalaryProfileDto> Handle(SaveSalaryProfileCommand request, CancellationToken cancellationToken)
    {
        var grade = await payroll.GetGradeAsync(request.Terms.PayGradeId, cancellationToken);
        if (grade is not { IsActive: true })
        {
            throw new NotFoundException(PayrollMessages.GradeNotFoundCode, "payGradeId", PayrollMessages.GradeNotFound);
        }

        // The admin's minimum check uses region I, the strictest; a manager's uses their lot's region
        var region = 1;
        if (request.LotId is { } lotId)
        {
            var onLot = (await lots.GetActiveAssignmentsByLotIdAsync(lotId, cancellationToken)).Any(a => a.StaffUserId == request.StaffUserId);
            if (!onLot)
            {
                throw new BusinessRuleException(PayrollMessages.StaffNotOnLot, PayrollMessages.StaffNotOnLotCode);
            }

            if (grade.Category == PayGradeCategory.Manager)
            {
                throw new BusinessRuleException(PayrollMessages.ManagerGradeNotAllowed, PayrollMessages.GradeNotAllowedCode);
            }

            region = (await payroll.GetLotSettingAsync(lotId, cancellationToken))?.Region ?? 1;
        }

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
