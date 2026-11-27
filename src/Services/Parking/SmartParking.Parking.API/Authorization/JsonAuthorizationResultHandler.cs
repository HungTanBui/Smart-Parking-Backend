using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.API.Authorization;

/// <summary>
/// Writes 403 responses in the standard API error format with a localized Vietnamese message.
/// </summary>
public class JsonAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    /// <summary>
    /// Handles authorization results and writes a localized 403 JSON response when access is forbidden.
    /// </summary>
    /// <param name="next">The next middleware delegate.</param>
    /// <param name="context">The HTTP context.</param>
    /// <param name="policy">The authorization policy evaluated.</param>
    /// <param name="authorizeResult">The policy evaluation result.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden && context.User.Identity?.IsAuthenticated == true)
        {
            var error = ApiErrorResponse.Fail(ParkingLotMessages.Forbidden, ErrorCodes.CODE_FORBIDDEN);

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(error, JsonOptions), context.RequestAborted);
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
