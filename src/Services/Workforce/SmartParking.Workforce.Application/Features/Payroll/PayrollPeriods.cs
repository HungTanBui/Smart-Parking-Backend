using SmartParking.Shared.Contracts.Auditing;
using System.Globalization;
using System.Text;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Payroll;

// ── DTOs ────────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>A payroll period without its payslips.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="ParkingLotId">The lot.</param>
/// <param name="Year">Year.</param>
/// <param name="Month">Month.</param>
/// <param name="Status">Workflow state.</param>
/// <param name="StandardDays">Working days of the month.</param>
/// <param name="CalculatedAt">Last calculation.</param>
/// <param name="ApprovedAt">Approval time.</param>
/// <param name="FinalizedAt">Finalization time.</param>
/// <param name="PaidOn">Payment date.</param>
public sealed record PayrollPeriodSummaryDto(
    Guid Id,
    Guid ParkingLotId,
    int Year,
    int Month,
    string Status,
    int StandardDays,
    DateTimeOffset CalculatedAt,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? FinalizedAt,
    string? PaidOn)
{
    /// <summary>
    /// Maps a period.
    /// </summary>
    /// <param name="p">The period.</param>
    /// <returns>The DTO.</returns>
    public static PayrollPeriodSummaryDto From(PayrollPeriod p) => new(p.Id, p.ParkingLotId, p.Year, p.Month, p.Status.ToString(),
        p.StandardDays, p.CalculatedAt, p.ApprovedAt, p.FinalizedAt, p.PaidOn is { } d ? ShiftFormat.Date(d) : null);
}

/// <summary>One row of the payroll table.</summary>
/// <param name="Id">Payslip identifier.</param>
/// <param name="StaffUserId">The person.</param>
/// <param name="StaffName">The person's name.</param>
/// <param name="GradeTitle">Grade.</param>
/// <param name="ContractType">Contract type.</param>
/// <param name="PaidDays">Days paid.</param>
/// <param name="PremiumHours">Overtime and rest/holiday hours.</param>
/// <param name="Gross">Total income.</param>
/// <param name="EmployeeInsurance">Employee insurance.</param>
/// <param name="Tax">Income tax.</param>
/// <param name="Bonus">Bonus.</param>
/// <param name="Advance">Advance taken back.</param>
/// <param name="Deduction">Damage deduction.</param>
/// <param name="Net">Take-home pay.</param>
/// <param name="EmployerCost">Employer cost.</param>
public sealed record PayslipRowDto(
    Guid Id,
    Guid StaffUserId,
    string StaffName,
    string GradeTitle,
    string ContractType,
    decimal PaidDays,
    decimal PremiumHours,
    decimal Gross,
    decimal EmployeeInsurance,
    decimal Tax,
    decimal Bonus,
    decimal Advance,
    decimal Deduction,
    decimal Net,
    decimal EmployerCost)
{
    /// <summary>
    /// Maps a payslip.
    /// </summary>
    /// <param name="s">The payslip.</param>
    /// <returns>The row.</returns>
    public static PayslipRowDto From(Payslip s) => new(s.Id, s.StaffUserId, s.StaffName, s.GradeTitle, s.ContractType.ToString(),
        s.PaidDays, Math.Round(s.PremiumMinutes / 60m, 2), s.Gross, s.EmployeeInsurance, s.Tax, s.Bonus, s.Advance, s.Deduction, s.Net, s.EmployerCost);
}

/// <summary>A person left out of the period for lack of a salary profile.</summary>
/// <param name="StaffUserId">The person.</param>
/// <param name="FullName">The name, when known.</param>
public sealed record MissingProfileDto(Guid StaffUserId, string? FullName);

/// <summary>A payroll period with its table.</summary>
/// <param name="Period">The period.</param>
/// <param name="Payslips">One row per person.</param>
/// <param name="MissingProfiles">People left out.</param>
/// <param name="TotalGross">Sum of income.</param>
/// <param name="TotalNet">Sum of take-home pay.</param>
/// <param name="TotalEmployerCost">Sum of employer cost.</param>
public sealed record PayrollPeriodDto(
    PayrollPeriodSummaryDto Period,
    IReadOnlyList<PayslipRowDto> Payslips,
    IReadOnlyList<MissingProfileDto> MissingProfiles,
    decimal TotalGross,
    decimal TotalNet,
    decimal TotalEmployerCost);

/// <summary>A payslip line.</summary>
/// <param name="Code">Code.</param>
/// <param name="Label">Label.</param>
/// <param name="Group">Earning, Deduction or EmployerCost.</param>
/// <param name="Quantity">Days, hours or base.</param>
/// <param name="Rate">Unit rate or percentage.</param>
/// <param name="Amount">Amount.</param>
public sealed record PayslipLineDto(string Code, string Label, string Group, decimal? Quantity, decimal? Rate, decimal Amount);

/// <summary>A full payslip (labour code art. 95: pay, overtime, night work, deductions).</summary>
/// <param name="Row">The totals.</param>
/// <param name="PeriodId">The period.</param>
/// <param name="Year">Year.</param>
/// <param name="Month">Month.</param>
/// <param name="Status">The period's state.</param>
/// <param name="StandardDays">Working days of the month.</param>
/// <param name="TaxableIncome">Taxable income.</param>
/// <param name="AssessableIncome">Income the tax rates apply to.</param>
/// <param name="AdjustmentNote">Note of the adjustments.</param>
/// <param name="Lines">The lines.</param>
public sealed record PayslipDto(
    PayslipRowDto Row,
    Guid PeriodId,
    int Year,
    int Month,
    string Status,
    int StandardDays,
    decimal TaxableIncome,
    decimal AssessableIncome,
    string? AdjustmentNote,
    IReadOnlyList<PayslipLineDto> Lines)
{
    /// <summary>
    /// Maps a payslip and its period.
    /// </summary>
    /// <param name="s">The payslip (lines loaded).</param>
    /// <param name="p">Its period.</param>
    /// <returns>The DTO.</returns>
    public static PayslipDto From(Payslip s, PayrollPeriod p) => new(PayslipRowDto.From(s), p.Id, p.Year, p.Month, p.Status.ToString(),
        p.StandardDays, s.TaxableIncome, s.AssessableIncome, s.AdjustmentNote,
        s.Lines.OrderBy(l => l.SortOrder).Select(l => new PayslipLineDto(l.Code, l.Label, l.Group.ToString(), l.Quantity, l.Rate, l.Amount)).ToList());
}

/// <summary>What the lot's manager does to a period.</summary>
public enum PayrollPeriodAction
{
    /// <summary>Draft → Approved.</summary>
    Approve = 0,

    /// <summary>Approved → Draft.</summary>
    Reopen = 1,

    /// <summary>Approved → Finalized (payslips released).</summary>
    Finalize = 2,

    /// <summary>Finalized → Paid.</summary>
    MarkPaid = 3
}

/// <summary>Loads periods and checks they belong to the caller's lot.</summary>
internal static class PayrollAccess
{
    /// <summary>
    /// Loads a period of the manager's lot.
    /// </summary>
    /// <param name="payroll">Payroll storage.</param>
    /// <param name="periodId">The period.</param>
    /// <param name="lotId">The manager's lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period with payslips.</returns>
    /// <exception cref="NotFoundException">No such period for the caller.</exception>
    public static async Task<PayrollPeriod> LoadAsync(IPayrollRepository payroll, Guid periodId, Guid lotId, CancellationToken ct)
    {
        var period = await payroll.GetPeriodAsync(periodId, ct);
        if (period == null || period.ParkingLotId != lotId)
        {
            throw new NotFoundException(PayrollMessages.PeriodNotFoundCode, "periodId", PayrollMessages.PeriodNotFound);
        }

        return period;
    }

    /// <summary>
    /// Throws the team's 400 error unless the period is a draft.
    /// </summary>
    /// <param name="period">The period.</param>
    /// <exception cref="BusinessRuleException">The period is not a draft.</exception>
    public static void EnsureDraft(PayrollPeriod period)
    {
        if (period.Status != PayrollPeriodStatus.Draft)
        {
            throw new BusinessRuleException(PayrollMessages.PeriodState, PayrollMessages.PeriodStateCode);
        }
    }

    /// <summary>
    /// Builds the period view with the names of the people left out.
    /// </summary>
    /// <param name="period">The period.</param>
    /// <param name="directory">Names.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The view.</returns>
    public static async Task<PayrollPeriodDto> ToDtoAsync(PayrollPeriod period, IStaffDirectory directory, CancellationToken ct)
    {
        var missing = period.MissingProfileIds();
        var names = missing.Count == 0 ? new Dictionary<Guid, StaffBasicInfo>() : (await directory.GetByIdsAsync(missing, ct)).Found;
        var rows = period.Payslips.Select(PayslipRowDto.From).OrderBy(r => r.StaffName, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new PayrollPeriodDto(PayrollPeriodSummaryDto.From(period), rows,
            missing.Select(id => new MissingProfileDto(id, names.TryGetValue(id, out var n) ? n.FullName : null)).ToList(),
            rows.Sum(r => r.Gross), rows.Sum(r => r.Net), rows.Sum(r => r.EmployerCost));
    }
}

// ── Create and recalculate ──────────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// The lot's manager creates and computes a month's payroll of the lot, from the locked attendance.
/// </summary>
/// <param name="LotId">The lot.</param>
/// <param name="Year">Year.</param>
/// <param name="Month">Month.</param>
/// <param name="ByUserId">The manager.</param>
public sealed record CreatePayrollPeriodCommand(Guid LotId, int Year, int Month, Guid ByUserId) : IRequest<PayrollPeriodDto>;

/// <summary>Validates <see cref="CreatePayrollPeriodCommand"/>.</summary>
public sealed class CreatePayrollPeriodValidator : AbstractValidator<CreatePayrollPeriodCommand>
{
    /// <summary>Initializes the rules.</summary>
    public CreatePayrollPeriodValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
        RuleFor(x => x.Month).InclusiveBetween(1, 12);
    }
}

/// <summary>Handles <see cref="CreatePayrollPeriodCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="locks">Attendance period locks.</param>
/// <param name="runner">Payroll calculation.</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class CreatePayrollPeriodHandler(
    IPayrollRepository payroll,
    IAttendancePeriodLockRepository locks,
    PayrollRunner runner,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<CreatePayrollPeriodCommand, PayrollPeriodDto>
{
    /// <summary>
    /// Checks the month is over, not done yet and fully locked, then computes the draft.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The draft period.</returns>
    /// <exception cref="BusinessRuleException">The month is not over or its attendance is not locked.</exception>
    /// <exception cref="ConflictException">The month already has a period.</exception>
    public async Task<PayrollPeriodDto> Handle(CreatePayrollPeriodCommand request, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var period = PayrollPeriod.Create(request.LotId, request.Year, request.Month, request.ByUserId, now);
        if (period.LastDay >= ShiftFormat.VietnamToday(now))
        {
            throw new BusinessRuleException(PayrollMessages.PeriodNotOver, PayrollMessages.PeriodNotOverCode);
        }

        if (await payroll.PeriodExistsAsync(request.LotId, request.Year, request.Month, cancellationToken))
        {
            throw new ConflictException(PayrollMessages.PeriodExists, PayrollMessages.PeriodExistsCode);
        }

        var lotLocks = await locks.GetByLotAsync(request.LotId, cancellationToken);
        for (var d = period.FirstDay; d <= period.LastDay; d = d.AddDays(1))
        {
            var day = d;
            if (!lotLocks.Any(l => l.FromDate <= day && day <= l.ToDate))
            {
                throw new BusinessRuleException(PayrollMessages.PeriodNotLocked, PayrollMessages.PeriodNotLockedCode);
            }
        }

        await runner.RunAsync(period, new Dictionary<Guid, PayrollAdjustment>(), now, cancellationToken);
        payroll.Add(period);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await PayrollAccess.ToDtoAsync(period, directory, cancellationToken);
    }
}

/// <summary>Recomputes a draft (after attendance, profile or rule changes), keeping the adjustments.</summary>
/// <param name="PeriodId">The period.</param>
/// <param name="LotId">The manager's lot.</param>
public sealed record RecalculatePayrollPeriodCommand(Guid PeriodId, Guid LotId) : IRequest<PayrollPeriodDto>;

/// <summary>Handles <see cref="RecalculatePayrollPeriodCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="runner">Payroll calculation.</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class RecalculatePayrollPeriodHandler(
    IPayrollRepository payroll,
    PayrollRunner runner,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<RecalculatePayrollPeriodCommand, PayrollPeriodDto>
{
    /// <summary>
    /// Recomputes the draft.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recomputed period.</returns>
    public async Task<PayrollPeriodDto> Handle(RecalculatePayrollPeriodCommand request, CancellationToken cancellationToken)
    {
        var period = await PayrollAccess.LoadAsync(payroll, request.PeriodId, request.LotId, cancellationToken);
        PayrollAccess.EnsureDraft(period);
        await runner.RunAsync(period, period.Payslips.ToDictionary(p => p.StaffUserId, p => p.Adjustments), time.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await PayrollAccess.ToDtoAsync(period, directory, cancellationToken);
    }
}

/// <summary>Sets the bonus, advance and damage deduction of one payslip of a draft, then recomputes.</summary>
/// <param name="PeriodId">The period.</param>
/// <param name="LotId">The manager's lot.</param>
/// <param name="PayslipId">The payslip.</param>
/// <param name="Bonus">Bonus.</param>
/// <param name="Advance">Advance taken back.</param>
/// <param name="Deduction">Damage deduction.</param>
/// <param name="Note">Why.</param>
public sealed record AdjustPayslipCommand(Guid PeriodId, Guid LotId, Guid PayslipId, decimal Bonus, decimal Advance, decimal Deduction, string? Note)
    : IRequest<PayrollPeriodDto>;

/// <summary>Validates <see cref="AdjustPayslipCommand"/>.</summary>
public sealed class AdjustPayslipValidator : AbstractValidator<AdjustPayslipCommand>
{
    /// <summary>Initializes the rules.</summary>
    public AdjustPayslipValidator()
    {
        RuleFor(x => x.Bonus).InclusiveBetween(0, 1_000_000_000);
        RuleFor(x => x.Advance).InclusiveBetween(0, 1_000_000_000);
        RuleFor(x => x.Deduction).InclusiveBetween(0, 1_000_000_000);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

/// <summary>Handles <see cref="AdjustPayslipCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="runner">Payroll calculation.</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class AdjustPayslipHandler(
    IPayrollRepository payroll,
    PayrollRunner runner,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    IAuditTrail? auditTrail = null) : IRequestHandler<AdjustPayslipCommand, PayrollPeriodDto>
{
    /// <summary>
    /// Stores the adjustment and recomputes the draft (the deduction cap is checked by the calculation).
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recomputed period.</returns>
    /// <exception cref="NotFoundException">The payslip is not in the period.</exception>
    public async Task<PayrollPeriodDto> Handle(AdjustPayslipCommand request, CancellationToken cancellationToken)
    {
        var period = await PayrollAccess.LoadAsync(payroll, request.PeriodId, request.LotId, cancellationToken);
        PayrollAccess.EnsureDraft(period);
        var slip = period.Payslips.FirstOrDefault(p => p.Id == request.PayslipId)
            ?? throw new NotFoundException(PayrollMessages.PayslipNotFoundCode, "payslipId", PayrollMessages.PayslipNotFound);
        var adjustments = period.Payslips.ToDictionary(p => p.StaffUserId, p => p.Adjustments);
        var previous = slip.Adjustments;
        adjustments[slip.StaffUserId] = new PayrollAdjustment(request.Bonus, request.Advance, request.Deduction, request.Note);
        await runner.RunAsync(period, adjustments, time.GetUtcNow(), cancellationToken);
        auditTrail?.Record(new AuditEntry(AuditModules.Workforce, AuditActions.PayrollAdjust, "Payslip", request.PayslipId.ToString())
        {
            LotId = request.LotId,
            Reason = request.Note,
            Before = new { bonus = previous?.Bonus, advance = previous?.Advance, deduction = previous?.Deduction },
            After = new { bonus = request.Bonus, advance = request.Advance, deduction = request.Deduction }
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await PayrollAccess.ToDtoAsync(period, directory, cancellationToken);
    }
}

// ── Workflow ────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>The lot's manager moves a period of the lot along: approve, reopen, finalize or mark paid.</summary>
/// <param name="PeriodId">The period.</param>
/// <param name="LotId">The manager's lot.</param>
/// <param name="Action">What to do.</param>
/// <param name="ManagerId">The manager.</param>
/// <param name="PaidOn">Payment date (mark paid only).</param>
public sealed record ChangePayrollPeriodCommand(Guid PeriodId, Guid LotId, PayrollPeriodAction Action, Guid ManagerId, DateOnly? PaidOn)
    : IRequest<PayrollPeriodSummaryDto>;

/// <summary>Validates <see cref="ChangePayrollPeriodCommand"/>.</summary>
public sealed class ChangePayrollPeriodValidator : AbstractValidator<ChangePayrollPeriodCommand>
{
    /// <summary>Initializes the rules.</summary>
    public ChangePayrollPeriodValidator()
    {
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.PaidOn).NotNull().When(x => x.Action == PayrollPeriodAction.MarkPaid).WithMessage("Cần ngày trả lương.");
    }
}

/// <summary>Handles <see cref="ChangePayrollPeriodCommand"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class ChangePayrollPeriodHandler(IPayrollRepository payroll, IUnitOfWork unitOfWork, TimeProvider time, IAuditTrail? auditTrail = null)
    : IRequestHandler<ChangePayrollPeriodCommand, PayrollPeriodSummaryDto>
{
    /// <summary>
    /// Applies the step; a step out of order is a 400 error, a period of another lot is not found.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The period.</returns>
    /// <exception cref="NotFoundException">The lot has no such period.</exception>
    /// <exception cref="BusinessRuleException">The period is not in the state the step needs.</exception>
    public async Task<PayrollPeriodSummaryDto> Handle(ChangePayrollPeriodCommand request, CancellationToken cancellationToken)
    {
        var period = await PayrollAccess.LoadAsync(payroll, request.PeriodId, request.LotId, cancellationToken);
        var now = time.GetUtcNow();
        try
        {
            switch (request.Action)
            {
                case PayrollPeriodAction.Approve:
                    period.Approve(request.ManagerId, now);
                    break;
                case PayrollPeriodAction.Reopen:
                    period.Reopen();
                    break;
                case PayrollPeriodAction.Finalize:
                    period.Finalize(request.ManagerId, now);
                    break;
                default:
                    period.MarkPaid(request.PaidOn!.Value);
                    break;
            }
        }
        catch (InvalidOperationException)
        {
            throw new BusinessRuleException(PayrollMessages.PeriodState, PayrollMessages.PeriodStateCode);
        }

        var action = request.Action switch
        {
            PayrollPeriodAction.Approve => AuditActions.PayrollApprove,
            PayrollPeriodAction.Reopen => AuditActions.PayrollReopen,
            PayrollPeriodAction.Finalize => AuditActions.PayrollFinalize,
            _ => AuditActions.PayrollMarkPaid
        };
        auditTrail?.Record(new AuditEntry(AuditModules.Workforce, action, "PayrollPeriod", period.Id.ToString())
        {
            LotId = request.LotId,
            After = new { paidOn = request.PaidOn }
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PayrollPeriodSummaryDto.From(period);
    }
}

// ── Reading ─────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Lists a lot's periods (its manager; payroll belongs to the lot, so the admin does not read it).</summary>
/// <param name="LotId">The manager's lot.</param>
/// <param name="Status">Only this state.</param>
public sealed record GetPayrollPeriodsQuery(Guid LotId, PayrollPeriodStatus? Status) : IRequest<IReadOnlyList<PayrollPeriodSummaryDto>>;

/// <summary>Handles <see cref="GetPayrollPeriodsQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetPayrollPeriodsHandler(IPayrollRepository payroll) : IRequestHandler<GetPayrollPeriodsQuery, IReadOnlyList<PayrollPeriodSummaryDto>>
{
    /// <summary>
    /// Lists the periods, newest month first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The periods.</returns>
    public async Task<IReadOnlyList<PayrollPeriodSummaryDto>> Handle(GetPayrollPeriodsQuery request, CancellationToken cancellationToken) =>
        (await payroll.GetPeriodsAsync(request.LotId, request.Status, cancellationToken))
        .Select(PayrollPeriodSummaryDto.From).ToList();
}

/// <summary>Gets a period with its table.</summary>
/// <param name="PeriodId">The period.</param>
/// <param name="LotId">The manager's lot.</param>
public sealed record GetPayrollPeriodQuery(Guid PeriodId, Guid LotId) : IRequest<PayrollPeriodDto>;

/// <summary>Handles <see cref="GetPayrollPeriodQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
/// <param name="directory">Names.</param>
public sealed class GetPayrollPeriodHandler(IPayrollRepository payroll, IStaffDirectory directory) : IRequestHandler<GetPayrollPeriodQuery, PayrollPeriodDto>
{
    /// <summary>
    /// Gets the period.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The period.</returns>
    public async Task<PayrollPeriodDto> Handle(GetPayrollPeriodQuery request, CancellationToken cancellationToken) =>
        await PayrollAccess.ToDtoAsync(await PayrollAccess.LoadAsync(payroll, request.PeriodId, request.LotId, cancellationToken), directory, cancellationToken);
}

/// <summary>Gets one payslip of a lot's period (its manager).</summary>
/// <param name="PeriodId">The period.</param>
/// <param name="LotId">The manager's lot.</param>
/// <param name="PayslipId">The payslip.</param>
public sealed record GetPeriodPayslipQuery(Guid PeriodId, Guid LotId, Guid PayslipId) : IRequest<PayslipDto>;

/// <summary>Handles <see cref="GetPeriodPayslipQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetPeriodPayslipHandler(IPayrollRepository payroll) : IRequestHandler<GetPeriodPayslipQuery, PayslipDto>
{
    /// <summary>
    /// Gets the payslip with its lines.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The payslip.</returns>
    /// <exception cref="NotFoundException">The payslip is not in the period.</exception>
    public async Task<PayslipDto> Handle(GetPeriodPayslipQuery request, CancellationToken cancellationToken)
    {
        var period = await PayrollAccess.LoadAsync(payroll, request.PeriodId, request.LotId, cancellationToken);
        var slip = period.Payslips.FirstOrDefault(p => p.Id == request.PayslipId)
            ?? throw new NotFoundException(PayrollMessages.PayslipNotFoundCode, "payslipId", PayrollMessages.PayslipNotFound);
        return PayslipDto.From(slip, period);
    }
}

/// <summary>Exports a period as a CSV payroll table (UTF-8 with BOM, opens in Excel).</summary>
/// <param name="PeriodId">The period.</param>
/// <param name="LotId">The manager's lot.</param>
public sealed record ExportPayrollPeriodQuery(Guid PeriodId, Guid LotId) : IRequest<PayrollExportDto>;

/// <summary>A CSV file.</summary>
/// <param name="FileName">Suggested file name.</param>
/// <param name="Content">UTF-8 bytes with BOM.</param>
public sealed record PayrollExportDto(string FileName, byte[] Content);

/// <summary>Handles <see cref="ExportPayrollPeriodQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class ExportPayrollPeriodHandler(IPayrollRepository payroll) : IRequestHandler<ExportPayrollPeriodQuery, PayrollExportDto>
{
    /// <summary>
    /// Writes one row per payslip and a total row.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The file.</returns>
    public async Task<PayrollExportDto> Handle(ExportPayrollPeriodQuery request, CancellationToken cancellationToken)
    {
        var period = await PayrollAccess.LoadAsync(payroll, request.PeriodId, request.LotId, cancellationToken);
        var csv = new StringBuilder();
        csv.AppendLine("Họ tên,Bậc lương,Hợp đồng,Ngày công,Giờ làm thêm,Tổng thu nhập,BH người lao động,Thuế TNCN,Thưởng,Tạm ứng,Khấu trừ,Thực nhận,Chi phí doanh nghiệp");
        var slips = period.Payslips.OrderBy(p => p.StaffName, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var s in slips)
        {
            csv.AppendLine(string.Join(',', Text(s.StaffName), Text(s.GradeTitle), s.ContractType, Number(s.PaidDays), Number(s.PremiumMinutes / 60m),
                Number(s.Gross), Number(s.EmployeeInsurance), Number(s.Tax), Number(s.Bonus), Number(s.Advance), Number(s.Deduction),
                Number(s.Net), Number(s.EmployerCost)));
        }

        csv.AppendLine(string.Join(',', "Tổng cộng", "", "", "", "", Number(slips.Sum(s => s.Gross)), Number(slips.Sum(s => s.EmployeeInsurance)),
            Number(slips.Sum(s => s.Tax)), Number(slips.Sum(s => s.Bonus)), Number(slips.Sum(s => s.Advance)), Number(slips.Sum(s => s.Deduction)),
            Number(slips.Sum(s => s.Net)), Number(slips.Sum(s => s.EmployerCost))));
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return new PayrollExportDto($"bang-luong-{period.ParkingLotId.ToString("N")[..8]}-{period.Year}-{period.Month:00}.csv", bytes);
    }

    /// <summary>
    /// Quotes a text cell (and neutralises formula injection).
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The CSV cell.</returns>
    private static string Text(string value)
    {
        var safe = value.Length > 0 && "=+-@".Contains(value[0]) ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>
    /// Formats a number with an invariant dot.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The CSV cell.</returns>
    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

// ── Staff ───────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Lists the caller's released payslips (finalized or paid periods).</summary>
/// <param name="StaffUserId">The caller.</param>
public sealed record GetMyPayslipsQuery(Guid StaffUserId) : IRequest<IReadOnlyList<PayslipDto>>;

/// <summary>Handles <see cref="GetMyPayslipsQuery"/>.</summary>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetMyPayslipsHandler(IPayrollRepository payroll) : IRequestHandler<GetMyPayslipsQuery, IReadOnlyList<PayslipDto>>
{
    /// <summary>
    /// Lists the payslips, newest month first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The payslips.</returns>
    public async Task<IReadOnlyList<PayslipDto>> Handle(GetMyPayslipsQuery request, CancellationToken cancellationToken) =>
        (await payroll.GetReleasedPayslipsAsync(request.StaffUserId, cancellationToken)).Select(x => PayslipDto.From(x.Payslip, x.Period)).ToList();
}
