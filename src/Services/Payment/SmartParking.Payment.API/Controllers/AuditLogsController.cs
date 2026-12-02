using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Read-only audit trail of cash handling. Admin reads everything; a manager must name a lot they manage
/// (same check as cash endpoints, staff excluded).
/// </summary>
[ApiController]
[Route("api/v1/audit-logs/payment")]
[Authorize(Roles = "Admin,Manager")]
public class AuditLogsController(IAuditLogReader reader, IParkingLotGateway parkingLots) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<AuditLogPage>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        await EnsureManagesLotAsync(filter.LotId, cancellationToken);
        return Ok(ApiResponse<AuditLogPage>.Ok(await reader.QueryAsync(filter, cancellationToken)));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<AuditLogSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Summary([FromQuery] AuditLogFilter filter, CancellationToken cancellationToken)
    {
        await EnsureManagesLotAsync(filter.LotId, cancellationToken);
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

        await EnsureManagesLotAsync(row.LotId, cancellationToken);
        return Ok(ApiResponse<AuditLogDto>.Ok(row));
    }

    private Task EnsureManagesLotAsync(Guid? lotId, CancellationToken cancellationToken) =>
        LotAccess.EnsureCanActAtLotAsync(parkingLots, lotId, GetUserId() ?? Guid.Empty, IsAdmin(), IsManager(),
            isStaff: false, cancellationToken);
}
