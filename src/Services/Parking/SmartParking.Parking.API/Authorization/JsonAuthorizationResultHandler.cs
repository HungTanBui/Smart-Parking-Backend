using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Enums;
using SmartParking.Parking.Application.Common.Models.Exceptions;

namespace SmartParking.Parking.API.Authorization;

/// <summary>
/// Writes 403 responses in the standard error format with a Vietnamese message.
/// Everything else (401 challenge incl. SESSION_TERMINATED from the shared JWT setup) keeps the default behavior.
/// </summary>
public class JsonAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver()
    };

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden && context.User.Identity?.IsAuthenticated == true)
        {
            var error = new ErrorMessage
            {
                Success = false,
                Message = ParkingLotMessages.Forbidden,
                ErrorCode = ErrorCode.Forbidden.ToString(),
                ErrorDetails =
                [
                    new ErrorDetail
                    {
                        ErrorMessage = ParkingLotMessages.Forbidden,
                        ErrorCode = ErrorCode.Forbidden.ToString(),
                        ErrorField = string.Empty
                    }
                ]
            };

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonConvert.SerializeObject(error, JsonSettings), context.RequestAborted);
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
