using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Enums;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.IsLotManagedBy;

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

    private readonly ISender _sender;

    public ManagedLotAccessFilter(ISender sender)
    {
        _sender = sender;
    }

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
            context.Result = new NotFoundObjectResult(new ErrorMessage
            {
                Success = false,
                Message = ParkingLotMessages.LotNotFound,
                ErrorCode = ErrorCode.NotFound.ToString(),
                ErrorDetails =
                [
                    new ErrorDetail
                    {
                        ErrorMessage = ParkingLotMessages.LotNotFound,
                        ErrorCode = ErrorCode.NotFound.ToString(),
                        ErrorField = LotIdRouteKey
                    }
                ]
            });
            return;
        }

        await next();
    }
}
