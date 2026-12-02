using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.API.Controllers;

/// <summary>
/// Read-only audit trail of session actions (fee overrides). Admin reads everything; a manager must name a lot
/// they run, checked by the same rule the session endpoints use.
/// </summary>
[ApiController]
[Route("api/v1/audit-logs/session")]
[Authorize(Roles = "Admin,Manager")]
public class AuditLogsController(IAuditLogReader reader) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<AuditLogPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        if (!IsAdmin())
            await Sender.Send(new EnsureLotAccessCommand(GetUserId(), GetUserRole(), filter.LotId, LotIdRequired: true), cancellationToken);

        return Ok(ApiResponse<AuditLogPage>.Ok(await reader.QueryAsync(filter, cancellationToken)));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Summary([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        if (!IsAdmin())
            await Sender.Send(new EnsureLotAccessCommand(GetUserId(), GetUserRole(), filter.LotId, LotIdRequired: true), cancellationToken);

        return Ok(ApiResponse<AuditLogSummary>.Ok(await reader.SummarizeAsync(filter, cancellationToken)));
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
    {
        var row = await reader.GetAsync(id, cancellationToken);
        // A manager must not learn that a row exists outside their lots, so both cases answer 404.
        if (row is null || (!IsAdmin() && row.LotId is null))
            return NotFound(ApiResponse<AuditLogDto>.Fail("Không tìm thấy bản ghi nhật ký.", (IDictionary<string, string[]>?)null));

        if (!IsAdmin())
            await Sender.Send(new EnsureLotAccessCommand(GetUserId(), GetUserRole(), row.LotId, LotIdRequired: true), cancellationToken);

        return Ok(ApiResponse<AuditLogDto>.Ok(row));
    }
}
