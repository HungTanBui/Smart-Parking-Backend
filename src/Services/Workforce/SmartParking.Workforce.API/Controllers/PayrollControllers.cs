using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Shared.Contracts.Responses;
using SmartParking.Workforce.API.Authorization;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.API.DTOs;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Application.Features.Requests;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>Admin (accounting/HR): statutory rules, pay scale, holidays, lot regions, managers' pay and the approval of every period.</summary>
[ApiController]
[Route("api/v1/admin/payroll")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AdminPayrollController : ApiControllerBase
{
    /// <summary>Lists the statutory rule sets, newest first.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rule sets.</returns>
    [HttpGet("rule-sets")]
    public async Task<IActionResult> GetRuleSets(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<RuleSetDto>>.Ok(await Sender.Send(new GetRuleSetsQuery(), ct)));

    /// <summary>Adds a rule set in force from its date (existing ones are never edited).</summary>
    /// <param name="body">The figures.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The new rule set (201).</returns>
    [HttpPost("rule-sets")]
    public async Task<IActionResult> AddRuleSet([FromBody] PayrollRuleValues body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<RuleSetDto>.Ok(await Sender.Send(new AddRuleSetCommand(body), ct)));

    /// <summary>Lists the pay grades.</summary>
    /// <param name="includeInactive">Include inactive grades.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grades.</returns>
    [HttpGet("grades")]
    public async Task<IActionResult> GetGrades([FromQuery] bool includeInactive, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PayGradeDto>>.Ok(await Sender.Send(new GetPayGradesQuery(includeInactive), ct)));

    /// <summary>Creates a pay grade.</summary>
    /// <param name="body">The grade.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grade (201).</returns>
    [HttpPost("grades")]
    public async Task<IActionResult> CreateGrade([FromBody] SavePayGradeRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<PayGradeDto>.Ok(await Sender.Send(ToCommand(null, body), ct)));

    /// <summary>Updates a pay grade.</summary>
    /// <param name="id">The grade.</param>
    /// <param name="body">The grade.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grade.</returns>
    [HttpPut("grades/{id:guid}")]
    public async Task<IActionResult> UpdateGrade(Guid id, [FromBody] SavePayGradeRequest body, CancellationToken ct) =>
        Ok(ApiResponse<PayGradeDto>.Ok(await Sender.Send(ToCommand(id, body), ct)));

    /// <summary>Lists the holidays of a year.</summary>
    /// <param name="year">The year.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The holidays.</returns>
    [HttpGet("holidays")]
    public async Task<IActionResult> GetHolidays([FromQuery] int year, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<HolidayDto>>.Ok(await Sender.Send(new GetHolidaysQuery(year), ct)));

    /// <summary>Adds a holiday.</summary>
    /// <param name="body">The holiday.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The holiday (201).</returns>
    [HttpPost("holidays")]
    public async Task<IActionResult> AddHoliday([FromBody] AddHolidayRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<HolidayDto>.Ok(await Sender.Send(new AddHolidayCommand(body.Date, body.Name), ct)));

    /// <summary>Deletes a holiday.</summary>
    /// <param name="id">The holiday.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>204.</returns>
    [HttpDelete("holidays/{id:guid}")]
    public async Task<IActionResult> DeleteHoliday(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteHolidayCommand(id), ct);
        return NoContent();
    }

    /// <summary>Gets a lot's minimum-wage region and weekly rest day.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The settings.</returns>
    [HttpGet("lot-settings/{lotId:guid}")]
    public async Task<IActionResult> GetLotSetting(Guid lotId, CancellationToken ct) =>
        Ok(ApiResponse<LotPayrollSettingDto>.Ok(await Sender.Send(new GetLotPayrollSettingQuery(lotId), ct)));

    /// <summary>Sets a lot's minimum-wage region and weekly rest day.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="body">The settings.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The settings.</returns>
    [HttpPut("lot-settings/{lotId:guid}")]
    public async Task<IActionResult> SaveLotSetting(Guid lotId, [FromBody] SaveLotPayrollSettingRequest body, CancellationToken ct) =>
        Ok(ApiResponse<LotPayrollSettingDto>.Ok(await Sender.Send(new SaveLotPayrollSettingCommand(lotId, body.Region, body.WeeklyRestDay), ct)));

    /// <summary>Lists the managers' salary profiles.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profiles.</returns>
    [HttpGet("profiles/managers")]
    public async Task<IActionResult> GetManagerProfiles(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SalaryProfileDto>>.Ok(await Sender.Send(new GetManagerProfilesQuery(), ct)));

    /// <summary>Sets anyone's salary profile (managers included).</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="body">The pay terms.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profile.</returns>
    [HttpPut("profiles/{staffUserId:guid}")]
    public async Task<IActionResult> SaveProfile(Guid staffUserId, [FromBody] SaveSalaryProfileRequest body, CancellationToken ct) =>
        Ok(ApiResponse<SalaryProfileDto>.Ok(await Sender.Send(new SaveSalaryProfileCommand(null, staffUserId, body.ToTerms(), GetUserId()), ct)));

    /// <summary>Lists periods: all, one lot's, or the managers'.</summary>
    /// <param name="lotId">Only this lot.</param>
    /// <param name="managersOnly">Only the managers' periods.</param>
    /// <param name="status">Only this state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The periods.</returns>
    [HttpGet("periods")]
    public async Task<IActionResult> GetPeriods([FromQuery] Guid? lotId, [FromQuery] bool managersOnly, [FromQuery] PayrollPeriodStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PayrollPeriodSummaryDto>>.Ok(await Sender.Send(new GetPayrollPeriodsQuery(lotId, managersOnly, status), ct)));

    /// <summary>Creates and computes the managers' payroll of a month.</summary>
    /// <param name="body">The month.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The draft (201).</returns>
    [HttpPost("periods/managers")]
    public async Task<IActionResult> CreateManagerPeriod([FromBody] CreatePayrollPeriodRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<PayrollPeriodDto>.Ok(
            await Sender.Send(new CreatePayrollPeriodCommand(null, body.Year, body.Month, GetUserId()), ct)));

    /// <summary>Gets a period with its table.</summary>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpGet("periods/{id:guid}")]
    public async Task<IActionResult> GetPeriod(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodDto>.Ok(await Sender.Send(new GetPayrollPeriodQuery(id, null), ct)));

    /// <summary>Gets one payslip of a period.</summary>
    /// <param name="id">The period.</param>
    /// <param name="payslipId">The payslip.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payslip.</returns>
    [HttpGet("periods/{id:guid}/payslips/{payslipId:guid}")]
    public async Task<IActionResult> GetPayslip(Guid id, Guid payslipId, CancellationToken ct) =>
        Ok(ApiResponse<PayslipDto>.Ok(await Sender.Send(new GetPeriodPayslipQuery(id, null, payslipId), ct)));

    /// <summary>Recomputes a draft.</summary>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPost("periods/{id:guid}/recalculate")]
    public async Task<IActionResult> Recalculate(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodDto>.Ok(await Sender.Send(new RecalculatePayrollPeriodCommand(id, null), ct)));

    /// <summary>Sets the bonus, advance and deduction of a payslip of a draft.</summary>
    /// <param name="id">The period.</param>
    /// <param name="payslipId">The payslip.</param>
    /// <param name="body">The adjustment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPut("periods/{id:guid}/payslips/{payslipId:guid}/adjustments")]
    public async Task<IActionResult> Adjust(Guid id, Guid payslipId, [FromBody] AdjustPayslipRequest body, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodDto>.Ok(await Sender.Send(
            new AdjustPayslipCommand(id, null, payslipId, body.Bonus, body.Advance, body.Deduction, body.Note), ct)));

    /// <summary>Approves a draft (no more edits).</summary>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPost("periods/{id:guid}/approve")]
    public Task<IActionResult> Approve(Guid id, CancellationToken ct) => Change(id, PayrollPeriodAction.Approve, null, ct);

    /// <summary>Sends an approved period back to draft.</summary>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPost("periods/{id:guid}/reopen")]
    public Task<IActionResult> Reopen(Guid id, CancellationToken ct) => Change(id, PayrollPeriodAction.Reopen, null, ct);

    /// <summary>Finalizes an approved period: the staff see their payslips.</summary>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPost("periods/{id:guid}/finalize")]
    public Task<IActionResult> Finalize(Guid id, CancellationToken ct) => Change(id, PayrollPeriodAction.Finalize, null, ct);

    /// <summary>Records the payment of a finalized period.</summary>
    /// <param name="id">The period.</param>
    /// <param name="body">The payment date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPost("periods/{id:guid}/mark-paid")]
    public Task<IActionResult> MarkPaid(Guid id, [FromBody] MarkPayrollPaidRequest body, CancellationToken ct) => Change(id, PayrollPeriodAction.MarkPaid, body.PaidOn, ct);

    /// <summary>Downloads a period as CSV.</summary>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The file.</returns>
    [HttpGet("periods/{id:guid}/export.csv")]
    public async Task<IActionResult> Export(Guid id, CancellationToken ct)
    {
        var file = await Sender.Send(new ExportPayrollPeriodQuery(id, null), ct);
        return File(file.Content, "text/csv; charset=utf-8", file.FileName);
    }

    /// <summary>
    /// Applies a workflow step.
    /// </summary>
    /// <param name="id">The period.</param>
    /// <param name="action">The step.</param>
    /// <param name="paidOn">Payment date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    private async Task<IActionResult> Change(Guid id, PayrollPeriodAction action, DateOnly? paidOn, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodSummaryDto>.Ok(await Sender.Send(new ChangePayrollPeriodCommand(id, action, GetUserId(), paidOn), ct)));

    /// <summary>
    /// Builds the grade command.
    /// </summary>
    /// <param name="id">The grade, or null to create.</param>
    /// <param name="b">The body.</param>
    /// <returns>The command.</returns>
    private static SavePayGradeCommand ToCommand(Guid? id, SavePayGradeRequest b) =>
        new(id, b.Code, b.Title, b.Category, b.Level, b.MonthlySalary, b.PositionAllowance, b.IsActive);
}

/// <summary>Lot manager: pay of the lot's staff (profiles, monthly payroll) and staff requests.</summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}/payroll")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public sealed class ManagerPayrollController : ApiControllerBase
{
    /// <summary>Gets the lot's minimum-wage region and weekly rest day.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The settings.</returns>
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(Guid lotId, CancellationToken ct) =>
        Ok(ApiResponse<LotPayrollSettingDto>.Ok(await Sender.Send(new GetLotPayrollSettingQuery(lotId), ct)));

    /// <summary>Lists the active pay grades.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grades.</returns>
    [HttpGet("grades")]
    public async Task<IActionResult> GetGrades(Guid lotId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PayGradeDto>>.Ok(await Sender.Send(new GetPayGradesQuery(false), ct)));

    /// <summary>Lists the lot's staff with their salary profiles.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The staff.</returns>
    [HttpGet("profiles")]
    public async Task<IActionResult> GetProfiles(Guid lotId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LotStaffPayDto>>.Ok(await Sender.Send(new GetLotStaffPayQuery(lotId), ct)));

    /// <summary>Sets the salary profile of a staff member on duty at the lot.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="body">The pay terms.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profile.</returns>
    [HttpPut("profiles/{staffUserId:guid}")]
    public async Task<IActionResult> SaveProfile(Guid lotId, Guid staffUserId, [FromBody] SaveSalaryProfileRequest body, CancellationToken ct) =>
        Ok(ApiResponse<SalaryProfileDto>.Ok(await Sender.Send(new SaveSalaryProfileCommand(lotId, staffUserId, body.ToTerms(), GetUserId()), ct)));

    /// <summary>Lists the lot's payroll periods.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The periods.</returns>
    [HttpGet("periods")]
    public async Task<IActionResult> GetPeriods(Guid lotId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PayrollPeriodSummaryDto>>.Ok(await Sender.Send(new GetPayrollPeriodsQuery(lotId, false, null), ct)));

    /// <summary>Creates and computes the lot's payroll of a month (its attendance must be locked).</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="body">The month.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The draft (201).</returns>
    [HttpPost("periods")]
    public async Task<IActionResult> CreatePeriod(Guid lotId, [FromBody] CreatePayrollPeriodRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<PayrollPeriodDto>.Ok(
            await Sender.Send(new CreatePayrollPeriodCommand(lotId, body.Year, body.Month, GetUserId()), ct)));

    /// <summary>Gets a period with its table.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpGet("periods/{id:guid}")]
    public async Task<IActionResult> GetPeriod(Guid lotId, Guid id, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodDto>.Ok(await Sender.Send(new GetPayrollPeriodQuery(id, lotId), ct)));

    /// <summary>Gets one payslip of a period.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The period.</param>
    /// <param name="payslipId">The payslip.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payslip.</returns>
    [HttpGet("periods/{id:guid}/payslips/{payslipId:guid}")]
    public async Task<IActionResult> GetPayslip(Guid lotId, Guid id, Guid payslipId, CancellationToken ct) =>
        Ok(ApiResponse<PayslipDto>.Ok(await Sender.Send(new GetPeriodPayslipQuery(id, lotId, payslipId), ct)));

    /// <summary>Recomputes a draft.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPost("periods/{id:guid}/recalculate")]
    public async Task<IActionResult> Recalculate(Guid lotId, Guid id, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodDto>.Ok(await Sender.Send(new RecalculatePayrollPeriodCommand(id, lotId), ct)));

    /// <summary>Sets the bonus, advance and deduction of a payslip of a draft.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The period.</param>
    /// <param name="payslipId">The payslip.</param>
    /// <param name="body">The adjustment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period.</returns>
    [HttpPut("periods/{id:guid}/payslips/{payslipId:guid}/adjustments")]
    public async Task<IActionResult> Adjust(Guid lotId, Guid id, Guid payslipId, [FromBody] AdjustPayslipRequest body, CancellationToken ct) =>
        Ok(ApiResponse<PayrollPeriodDto>.Ok(await Sender.Send(
            new AdjustPayslipCommand(id, lotId, payslipId, body.Bonus, body.Advance, body.Deduction, body.Note), ct)));

    /// <summary>Downloads a period as CSV.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The period.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The file.</returns>
    [HttpGet("periods/{id:guid}/export.csv")]
    public async Task<IActionResult> Export(Guid lotId, Guid id, CancellationToken ct)
    {
        var file = await Sender.Send(new ExportPayrollPeriodQuery(id, lotId), ct);
        return File(file.Content, "text/csv; charset=utf-8", file.FileName);
    }

    /// <summary>Lists the lot's overtime requests.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="status">Only this state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    [HttpGet("overtime")]
    public async Task<IActionResult> GetOvertime(Guid lotId, [FromQuery] OvertimeStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<OvertimeDto>>.Ok(await Sender.Send(new GetLotOvertimeQuery(lotId, status), ct)));

    /// <summary>Approves (within 40 h a month, 200 h a year) or rejects an overtime request.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The request.</param>
    /// <param name="body">The decision.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request.</returns>
    [HttpPost("overtime/{id:guid}/review")]
    public async Task<IActionResult> ReviewOvertime(Guid lotId, Guid id, [FromBody] ReviewStaffRequest body, CancellationToken ct) =>
        Ok(ApiResponse<OvertimeDto>.Ok(await Sender.Send(new ReviewOvertimeCommand(lotId, id, body.Approve, GetUserId(), body.Note), ct)));

    /// <summary>Lists the lot's leave requests.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="status">Only this state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    [HttpGet("leave")]
    public async Task<IActionResult> GetLeave(Guid lotId, [FromQuery] RequestStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LeaveDto>>.Ok(await Sender.Send(new GetLotLeaveQuery(lotId, status), ct)));

    /// <summary>Approves (the person's upcoming shifts on those days are removed) or rejects a leave request.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The request.</param>
    /// <param name="body">The decision.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request.</returns>
    [HttpPost("leave/{id:guid}/review")]
    public async Task<IActionResult> ReviewLeave(Guid lotId, Guid id, [FromBody] ReviewStaffRequest body, CancellationToken ct) =>
        Ok(ApiResponse<LeaveDto>.Ok(await Sender.Send(new ReviewLeaveCommand(lotId, id, body.Approve, GetUserId(), body.Note), ct)));

    /// <summary>Lists the lot's shift swaps.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="status">Only this state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swaps.</returns>
    [HttpGet("swaps")]
    public async Task<IActionResult> GetSwaps(Guid lotId, [FromQuery] RequestStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SwapDto>>.Ok(await Sender.Send(new GetLotSwapsQuery(lotId, status), ct)));

    /// <summary>Approves (the shifts change hands) or rejects a swap the colleague accepted.</summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="id">The swap.</param>
    /// <param name="body">The decision.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swap.</returns>
    [HttpPost("swaps/{id:guid}/review")]
    public async Task<IActionResult> ReviewSwap(Guid lotId, Guid id, [FromBody] ReviewStaffRequest body, CancellationToken ct) =>
        Ok(ApiResponse<SwapDto>.Ok(await Sender.Send(new ReviewSwapCommand(lotId, id, body.Approve, GetUserId(), body.Note), ct)));
}

/// <summary>Staff: payslips, overtime, leave and shift swaps.</summary>
[ApiController]
[Route("api/v1/staff")]
[Authorize(Roles = "Staff")]
public sealed class StaffRequestsController : ApiControllerBase
{
    /// <summary>Lists the caller's released payslips, newest first.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payslips.</returns>
    [HttpGet("payslips")]
    public async Task<IActionResult> GetPayslips(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PayslipDto>>.Ok(await Sender.Send(new GetMyPayslipsQuery(GetUserId()), ct)));

    /// <summary>Asks to work before or after one of the caller's shifts.</summary>
    /// <param name="body">The request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request (201).</returns>
    [HttpPost("overtime-requests")]
    public async Task<IActionResult> SubmitOvertime([FromBody] SubmitOvertimeRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<OvertimeDto>.Ok(
            await Sender.Send(new SubmitOvertimeCommand(GetUserId(), body.AssignmentId, body.StartsAt, body.EndsAt, body.Reason), ct)));

    /// <summary>Lists the caller's overtime requests.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    [HttpGet("overtime-requests")]
    public async Task<IActionResult> GetOvertime(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<OvertimeDto>>.Ok(await Sender.Send(new GetMyOvertimeQuery(GetUserId()), ct)));

    /// <summary>Asks for days off.</summary>
    /// <param name="body">The request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request (201).</returns>
    [HttpPost("leave-requests")]
    public async Task<IActionResult> SubmitLeave([FromBody] SubmitLeaveRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<LeaveDto>.Ok(
            await Sender.Send(new SubmitLeaveCommand(GetUserId(), body.Type, body.FromDate, body.ToDate, body.Reason), ct)));

    /// <summary>Gets the caller's annual leave balance of a year and their leave requests.</summary>
    /// <param name="year">The year.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The overview.</returns>
    [HttpGet("leave-requests")]
    public async Task<IActionResult> GetLeave([FromQuery] int year, CancellationToken ct) =>
        Ok(ApiResponse<LeaveOverviewDto>.Ok(await Sender.Send(new GetMyLeaveQuery(GetUserId(), year), ct)));

    /// <summary>Withdraws a pending leave request.</summary>
    /// <param name="id">The request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request.</returns>
    [HttpPost("leave-requests/{id:guid}/cancel")]
    public async Task<IActionResult> CancelLeave(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<LeaveDto>.Ok(await Sender.Send(new CancelLeaveCommand(GetUserId(), id), ct)));

    /// <summary>Lists the caller's colleagues at the lot with their upcoming shifts.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The colleagues.</returns>
    [HttpGet("shift-swaps/candidates")]
    public async Task<IActionResult> GetSwapCandidates(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SwapCandidateDto>>.Ok(await Sender.Send(new GetSwapCandidatesQuery(GetUserId()), ct)));

    /// <summary>Offers one of the caller's shifts to a colleague.</summary>
    /// <param name="body">The swap.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swap (201).</returns>
    [HttpPost("shift-swaps")]
    public async Task<IActionResult> CreateSwap([FromBody] CreateShiftSwapRequest body, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<SwapDto>.Ok(await Sender.Send(
            new CreateSwapCommand(GetUserId(), body.AssignmentId, body.ColleagueId, body.ColleagueAssignmentId, body.Message), ct)));

    /// <summary>Lists the swaps the caller sent or received.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swaps.</returns>
    [HttpGet("shift-swaps")]
    public async Task<IActionResult> GetSwaps(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SwapDto>>.Ok(await Sender.Send(new GetMySwapsQuery(GetUserId()), ct)));

    /// <summary>The colleague accepts a swap.</summary>
    /// <param name="id">The swap.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swap.</returns>
    [HttpPost("shift-swaps/{id:guid}/accept")]
    public Task<IActionResult> Accept(Guid id, CancellationToken ct) => Respond(id, SwapResponse.Accept, ct);

    /// <summary>The colleague declines a swap.</summary>
    /// <param name="id">The swap.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swap.</returns>
    [HttpPost("shift-swaps/{id:guid}/decline")]
    public Task<IActionResult> Decline(Guid id, CancellationToken ct) => Respond(id, SwapResponse.Decline, ct);

    /// <summary>The requester withdraws a swap.</summary>
    /// <param name="id">The swap.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swap.</returns>
    [HttpPost("shift-swaps/{id:guid}/cancel")]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Respond(id, SwapResponse.Cancel, ct);

    /// <summary>
    /// Sends the caller's move on a swap.
    /// </summary>
    /// <param name="id">The swap.</param>
    /// <param name="action">The move.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The swap.</returns>
    private async Task<IActionResult> Respond(Guid id, SwapResponse action, CancellationToken ct) =>
        Ok(ApiResponse<SwapDto>.Ok(await Sender.Send(new RespondSwapCommand(GetUserId(), id, action), ct)));
}
