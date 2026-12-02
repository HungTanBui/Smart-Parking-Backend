using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// Read-only audit trail of account administration. Account actions are not tied to a lot, so only Admin reads them.
/// </summary>
[ApiController]
[Route("api/v1/audit-logs/identity")]
[Route("api/audit-logs/identity")]
[Authorize(Roles = Roles.Admin)]
public class AuditLogsController(IAuditLogReader reader) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<AuditLogPage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken) =>
        Ok(ApiResponse<AuditLogPage>.Ok(await reader.QueryAsync(filter, cancellationToken)));

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogSummary>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken) =>
        Ok(ApiResponse<AuditLogSummary>.Ok(await reader.SummarizeAsync(filter, cancellationToken)));

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
    {
        var row = await reader.GetAsync(id, cancellationToken);
        return row is null
            ? NotFound(ApiResponse<AuditLogDto>.Fail("Không tìm thấy bản ghi nhật ký.", (IDictionary<string, string[]>?)null))
            : Ok(ApiResponse<AuditLogDto>.Ok(row));
    }
}
