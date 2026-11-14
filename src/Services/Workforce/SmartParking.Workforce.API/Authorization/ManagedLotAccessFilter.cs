using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Application.Common.Security;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.API.Authorization;

/// <summary>
/// On /api/v1/manager/... routes with a {lotId}: lets the request through only when the signed-in manager owns the lot
/// (asked from the Parking service). Anything else answers 404, so a manager cannot tell other lots exist.
/// </summary>
public class ManagedLotAccessFilter : IAsyncActionFilter
{
    private const string LotIdRouteKey = "lotId";

    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Creates the filter.
    /// </summary>
    /// <param name="lotAccess">Lot access rules.</param>
    public ManagedLotAccessFilter(LotAccess lotAccess)
    {
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Checks lot ownership before the action runs.
    /// </summary>
    /// <param name="context">The action context.</param>
    /// <param name="next">Runs the action.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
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
                      await _lotAccess.IsManagedByAsync(lotId, managerId, http.RequestAborted);
        if (!isOwner)
        {
            context.Result = new NotFoundObjectResult(new ErrorMessage
            {
                Success = false,
                Message = ShiftMessages.LotNotFound,
                ErrorCode = CommonErrorCodes.NotFound
            });
            return;
        }

        await next();
    }
}
