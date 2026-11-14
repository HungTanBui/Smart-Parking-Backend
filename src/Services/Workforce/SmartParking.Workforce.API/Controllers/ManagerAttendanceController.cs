using SmartParking.Shared.Contracts.Responses;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmartParking.Workforce.API.Authorization;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.API.DTOs;
using SmartParking.Workforce.Application.Common.Models;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>
/// Manager attendance endpoints for a parking lot: board, time edits, change history, batch approvals,
/// staff corrections, summary / CSV export, and period locks.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}/attendance")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public class ManagerAttendanceController : ApiControllerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManagerAttendanceController"/> class.
    /// </summary>
    /// <param name="sender">The MediatR sender.</param>
    public ManagerAttendanceController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Lists attendance rows for the lot within an inclusive date range (at most 31 days), optionally filtered by status.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="from">Optional start date (Vietnam date).</param>
    /// <param name="to">Optional end date (Vietnam date).</param>
    /// <param name="status">Status filter: all, pending, late, absent, or missing.</param>
    /// <param name="page">Page number from 1.</param>
    /// <param name="pageSize">Rows per page (1–100, default 20).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One page of attendance board rows.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AttendanceRowDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBoard(
        Guid lotId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? status = "all",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetAttendanceBoardQuery(lotId, from, to, status), cancellationToken);
        return Ok(ApiResponse<PagedResult<AttendanceRowDto>>.Ok(Paging.Of(result, page, pageSize)));
    }

    /// <summary>
    /// Edits the clock-in and/or clock-out times of an assignment, creating the attendance row if missing,
    /// recording a change log entry, and marking the attendance Approved.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="assignmentId">The shift assignment identifier.</param>
    /// <param name="request">The edit payload with times and reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated attendance row.</returns>
    [HttpPatch("{assignmentId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<AttendanceRowDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> EditAttendance(
        Guid lotId,
        Guid assignmentId,
        [FromBody] EditAttendanceRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new EditAttendanceCommand(
                lotId,
                assignmentId,
                request.ClockInAt,
                request.ClockOutAt,
                request.Reason,
                GetUserId()),
            cancellationToken);
        return Ok(ApiResponse<AttendanceRowDto>.Ok(result, ShiftMessages.AttendanceTimesUpdated));
    }

    /// <summary>
    /// Gets the time change log entries for a shift assignment.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="assignmentId">The shift assignment identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of change log entries.</returns>
    [HttpGet("{assignmentId:guid}/history")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<AttendanceChangeLogDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(
        Guid lotId,
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetAttendanceHistoryQuery(lotId, assignmentId), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AttendanceChangeLogDto>>.Ok(result));
    }

    /// <summary>
    /// Batch-approves attendance rows that exist and are not in a locked period.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="request">The assignment IDs and optional review note.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts of approved and skipped rows.</returns>
    [HttpPost("approve")]
    [ProducesResponseType(typeof(ApiResponse<ApproveAttendancesResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveAttendances(
        Guid lotId,
        [FromBody] ApproveAttendancesRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new ApproveAttendancesCommand(lotId, request.AssignmentIds ?? [], request.Note, GetUserId()),
            cancellationToken);
        return Ok(ApiResponse<ApproveAttendancesResultDto>.Ok(result, ShiftMessages.AttendanceApproved));
    }

    /// <summary>
    /// Lists attendance correction requests for the lot filtered by status.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="status">The correction status filter (defaults to Pending).</param>
    /// <param name="page">Page number from 1.</param>
    /// <param name="pageSize">Rows per page (1–100, default 20).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One page of correction DTOs.</returns>
    [HttpGet("corrections")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<CorrectionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCorrections(
        Guid lotId,
        [FromQuery] string? status = "Pending",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetCorrectionsQuery(lotId, status), cancellationToken);
        return Ok(ApiResponse<PagedResult<CorrectionDto>>.Ok(Paging.Of(result, page, pageSize)));
    }

    /// <summary>
    /// Approves a pending attendance correction request, applying its times and logging the change.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="correctionId">The correction identifier.</param>
    /// <param name="request">Optional review note payload.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated correction DTO.</returns>
    [HttpPost("corrections/{correctionId:guid}/approve")]
    [ProducesResponseType(typeof(ApiResponse<CorrectionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveCorrection(
        Guid lotId,
        Guid correctionId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewCorrectionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new ApproveCorrectionCommand(lotId, correctionId, request?.Note, GetUserId()),
            cancellationToken);
        return Ok(ApiResponse<CorrectionDto>.Ok(result, ShiftMessages.CorrectionApproved));
    }

    /// <summary>
    /// Rejects a pending attendance correction request with a required manager note.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="correctionId">The correction identifier.</param>
    /// <param name="request">The rejection note payload.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated correction DTO.</returns>
    [HttpPost("corrections/{correctionId:guid}/reject")]
    [ProducesResponseType(typeof(ApiResponse<CorrectionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectCorrection(
        Guid lotId,
        Guid correctionId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewCorrectionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new RejectCorrectionCommand(lotId, correctionId, request?.Note, GetUserId()),
            cancellationToken);
        return Ok(ApiResponse<CorrectionDto>.Ok(result, ShiftMessages.CorrectionRejected));
    }

    /// <summary>
    /// Gets the per-staff attendance summary for the lot over an inclusive date range.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="from">Optional start date (Vietnam date).</param>
    /// <param name="to">Optional end date (Vietnam date).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The per-staff attendance summary rows.</returns>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<StaffAttendanceSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummary(
        Guid lotId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetAttendanceSummaryQuery(lotId, from, to), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<StaffAttendanceSummaryDto>>.Ok(result));
    }

    /// <summary>
    /// Exports the per-staff attendance summary for the lot as a UTF-8 with BOM CSV file.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="from">Optional start date (Vietnam date).</param>
    /// <param name="to">Optional end date (Vietnam date).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The CSV file download response.</returns>
    [HttpGet("summary.csv")]
    // Không dùng [Produces("text/csv")]: nó ép cả lỗi 404 của ManagedLotAccessFilter thành 406.
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
    public async Task<IActionResult> ExportSummaryCsv(
        Guid lotId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ExportAttendanceSummaryCsvQuery(lotId, from, to), cancellationToken);
        return File(result.Content, "text/csv; charset=utf-8", result.FileName);
    }

    /// <summary>
    /// Locks an attendance period for the lot when no pending reviews or corrections remain.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="request">The inclusive date range to lock.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created period lock.</returns>
    [HttpPost("locks")]
    [ProducesResponseType(typeof(ApiResponse<AttendancePeriodLockDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> LockPeriod(
        Guid lotId,
        [FromBody] LockAttendancePeriodRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new LockAttendancePeriodCommand(lotId, request.ResolvedFrom, request.ResolvedTo, GetUserId()),
            cancellationToken);
        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<AttendancePeriodLockDto>.Ok(result, ShiftMessages.PeriodLocked));
    }

    /// <summary>
    /// Lists all locked attendance periods for the lot.
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of period locks.</returns>
    [HttpGet("locks")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<AttendancePeriodLockDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLocks(
        Guid lotId,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetAttendanceLocksQuery(lotId), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AttendancePeriodLockDto>>.Ok(result));
    }
}
