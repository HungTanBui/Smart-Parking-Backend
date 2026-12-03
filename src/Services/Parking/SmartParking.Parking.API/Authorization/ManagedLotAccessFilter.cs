using System.Collections.Concurrent;
using SmartParking.Shared.Contracts.Errors;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.IsLotManagedBy;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Parking.API.Authorization;

/// <summary>
/// On every /api/v1/manager/... request that targets a lot ({lotId} route value), lets the call through only when
/// the lot is assigned to the calling manager. Any other lot answers 404, so a manager never learns that other
/// managers' lots exist. Public routes of the same controllers (e.g. GET /api/v1/parking-lots/{lotId}/floors) are
/// left untouched. Role checks themselves are done by the ManagerOnly policy.
/// </summary>
public class ManagedLotAccessFilter : IAsyncActionFilter
{
    private const string LotIdRouteKey = "lotId";

    // shortcut: in-process throttle (per instance, lost on restart); denied rows cannot be deleted for 12 months, so
    // one row per manager, lot and minute keeps a probing manager from flooding the table. Use a shared cache if Parking scales out.
    private static readonly ConcurrentDictionary<(Guid ManagerId, Guid LotId), DateTime> LastDenied = new();

    private readonly ISender _sender;

    public ManagedLotAccessFilter(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Verifies that the authenticated manager owns the target lot in the route, returning 404 otherwise.
    /// </summary>
    /// <param name="context">The action executing context.</param>
    /// <param name="next">The action execution delegate.</param>
    /// <returns>A task representing the asynchronous filter execution.</returns>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!http.Request.Path.StartsWithSegments(AuthorizationPolicies.ManagerRoutePrefix) ||
            !context.RouteData.Values.TryGetValue(LotIdRouteKey, out var rawLotId) ||
            !Guid.TryParse(rawLotId?.ToString(), out var lotId))
        {
            await next();
            return;
        }

        var userValue = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var isOwner = Guid.TryParse(userValue, out var managerId) &&
                      await _sender.Send(new IsLotManagedByQuery(lotId, managerId), http.RequestAborted);

        if (!isOwner)
        {
            // A manager probing other lots is worth a trace; best-effort so the 404 is never replaced by a 500.
            if (ShouldAuditDenied(managerId, lotId, DateTime.UtcNow) &&
                http.RequestServices?.GetService(typeof(IAuditTrail)) is IAuditTrail audit)
            {
                await audit.WriteNowAsync(new AuditEntry(AuditModules.Parking, AuditActions.AccessDenied, "ParkingLot", lotId.ToString())
                {
                    LotId = lotId,
                    Outcome = AuditOutcome.Denied
                }, http.RequestAborted);
            }

            context.Result = new NotFoundObjectResult(new ErrorMessage
            {
                Success = false,
                Message = ErrorCodes.MSG_LOT_NOT_FOUND,
                ErrorCode = ErrorCodes.CODE_NOT_FOUND
            });
            return;
        }

        await next();
    }

    public static bool ShouldAuditDenied(Guid managerId, Guid lotId, DateTime nowUtc)
    {
        if (LastDenied.Count > 10_000)
            LastDenied.Clear();

        var key = (managerId, lotId);
        if (LastDenied.TryGetValue(key, out var last) && nowUtc - last < TimeSpan.FromMinutes(1))
            return false;

        LastDenied[key] = nowUtc;
        return true;
    }
}
