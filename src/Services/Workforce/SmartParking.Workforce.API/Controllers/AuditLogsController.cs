using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Responses;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.Application.Common.Security;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>
/// Read-only audit trail of attendance edits and payroll steps. Admin reads everything; a manager must name a lot
/// they manage, and any other lot answers 404 like the manager routes do.
/// </summary>
[ApiController]
[Route("api/v1/audit-logs/workforce")]
[Authorize(Roles = "Admin,Manager")]
public class AuditLogsController(IAuditLogReader reader, LotAccess lotAccess) : ApiControllerBase
{
    private bool IsAdmin => User.IsInRole("Admin");

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<AuditLogPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        if (!IsAdmin)
        {
            if (filter.LotId is not { } lotId || lotId == Guid.Empty)
                return BadRequest(ApiResponse<AuditLogPage>.Fail("Vui lòng chọn bãi đỗ xe (lotId).", (IDictionary<string, string[]>?)null));
            if (!await lotAccess.IsManagedByAsync(lotId, GetUserId(), cancellationToken))
                return NotFound(ApiResponse<AuditLogPage>.Fail("Không tìm thấy bãi đỗ xe.", (IDictionary<string, string[]>?)null));
        }

        return Ok(ApiResponse<AuditLogPage>.Ok(await reader.QueryAsync(filter, cancellationToken)));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Summary([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        if (!IsAdmin)
        {
            if (filter.LotId is not { } lotId || lotId == Guid.Empty)
                return BadRequest(ApiResponse<AuditLogSummary>.Fail("Vui lòng chọn bãi đỗ xe (lotId).", (IDictionary<string, string[]>?)null));
            if (!await lotAccess.IsManagedByAsync(lotId, GetUserId(), cancellationToken))
                return NotFound(ApiResponse<AuditLogSummary>.Fail("Không tìm thấy bãi đỗ xe.", (IDictionary<string, string[]>?)null));
        }

        return Ok(ApiResponse<AuditLogSummary>.Ok(await reader.SummarizeAsync(filter, cancellationToken)));
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
    {
        var row = await reader.GetAsync(id, cancellationToken);
        if (row is null || (!IsAdmin && (row.LotId is not { } lotId || !await lotAccess.IsManagedByAsync(lotId, GetUserId(), cancellationToken))))
            return NotFound(ApiResponse<AuditLogDto>.Fail("Không tìm thấy bản ghi nhật ký.", (IDictionary<string, string[]>?)null));

        return Ok(ApiResponse<AuditLogDto>.Ok(row));
    }
}
