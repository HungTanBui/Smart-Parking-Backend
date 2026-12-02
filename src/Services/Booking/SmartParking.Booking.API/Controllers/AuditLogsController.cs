using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Booking.API.Controllers.Base;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.API.Controllers;

/// <summary>
/// Read-only audit trail for booking administration actions.
/// Admins can query across all lots; Managers must scope queries to a lot they manage.
/// </summary>
[ApiController]
[Route("api/v1/audit-logs/booking")]
[Route("api/audit-logs/booking")]
[Authorize(Roles = "Admin,Manager")]
public class AuditLogsController(IAuditLogReader reader, LotAccess lotAccess) : ApiControllerBase
{
    /// <summary>
    /// Lists booking audit log entries matching the filter criteria.
    /// </summary>
    /// <param name="filter">Query filter parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A keyset-paginated page of audit log entries.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<AuditLogPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        var caller = GetLotCaller();
        if (!caller.IsAdmin)
        {
            if (!filter.LotId.HasValue || filter.LotId.Value == Guid.Empty)
            {
                return BadRequest(ApiResponse<AuditLogPage>.Fail("Vui lòng chọn bãi đỗ xe (lotId).", ErrorCodes.CODE_VALIDATION_FAILED));
            }

            if (!await lotAccess.CanManageAsync(caller, filter.LotId.Value, cancellationToken))
            {
                return NotFound(ApiResponse<AuditLogPage>.Fail("Không tìm thấy bãi đỗ xe.", ErrorCodes.CODE_NOT_FOUND));
            }
        }

        return Ok(ApiResponse<AuditLogPage>.Ok(await reader.QueryAsync(filter, cancellationToken)));
    }

    /// <summary>
    /// Counts audit rows per action and outcome for the same filters as the list (cursor and page size ignored).
    /// </summary>
    /// <param name="filter">Time range, lot, action/prefix/suffix and outcome filters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Row counts per action and outcome.</returns>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Summary([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        var caller = GetLotCaller();
        if (!caller.IsAdmin)
        {
            if (!filter.LotId.HasValue || filter.LotId.Value == Guid.Empty)
            {
                return BadRequest(ApiResponse<AuditLogSummary>.Fail("Vui lòng chọn bãi đỗ xe (lotId).", ErrorCodes.CODE_VALIDATION_FAILED));
            }

            if (!await lotAccess.CanManageAsync(caller, filter.LotId.Value, cancellationToken))
            {
                return NotFound(ApiResponse<AuditLogSummary>.Fail("Không tìm thấy bãi đỗ xe.", ErrorCodes.CODE_NOT_FOUND));
            }
        }

        return Ok(ApiResponse<AuditLogSummary>.Ok(await reader.SummarizeAsync(filter, cancellationToken)));
    }

    /// <summary>
    /// Retrieves a single booking audit log entry by identifier, including serialized before/after changes.
    /// </summary>
    /// <param name="id">Audit log identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The audit log entry, or 404 if not found or not accessible to the calling manager.</returns>
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
    {
        var row = await reader.GetAsync(id, cancellationToken);
        if (row is null)
        {
            return NotFound(ApiResponse<AuditLogDto>.Fail("Không tìm thấy bản ghi nhật ký.", ErrorCodes.CODE_NOT_FOUND));
        }

        var caller = GetLotCaller();
        if (!caller.IsAdmin &&
            (!row.LotId.HasValue || !await lotAccess.CanManageAsync(caller, row.LotId.Value, cancellationToken)))
        {
            return NotFound(ApiResponse<AuditLogDto>.Fail("Không tìm thấy bản ghi nhật ký.", ErrorCodes.CODE_NOT_FOUND));
        }

        return Ok(ApiResponse<AuditLogDto>.Ok(row));
    }
}
