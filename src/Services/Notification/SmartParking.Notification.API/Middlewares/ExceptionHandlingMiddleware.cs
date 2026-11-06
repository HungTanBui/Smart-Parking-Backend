using System.Text.Encodings.Web;
using System.Text.Json;
using FluentValidation;
using SmartParking.Notification.Application.Common;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Notification.API.Middlewares;

/// <summary>
/// Maps exceptions to the standard error envelope. The status comes from the exception type, never its message.
/// </summary>
public class ExceptionHandlingMiddleware : IMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    /// <summary>
    /// Creates the middleware.
    /// </summary>
    /// <param name="logger">Logger.</param>
    public ExceptionHandlingMiddleware(ILogger<ExceptionHandlingMiddleware> logger) => _logger = logger;

    /// <summary>
    /// Runs the rest of the pipeline and writes an error response on failure.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    /// <param name="next">Next delegate.</param>
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var (status, body) = Map(ex);
            if (status >= 500)
            {
                _logger.LogError(ex, "Unhandled exception in Notification Service");
            }

            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonOptions), context.RequestAborted);
        }
    }

    /// <summary>
    /// Maps an exception to a status code and error body.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Status and body.</returns>
    public static (int Status, ApiErrorResponse Body) Map(Exception exception) => exception switch
    {
        IAppError app => (ErrorKinds.ToStatusCode(app.Kind), ApiErrorResponse.Fail(exception.Message, app.ErrorCode)),
        ValidationException validation => (StatusCodes.Status400BadRequest, ApiErrorResponse.Fail(
            NotificationMessages.ValidationFailed,
            CommonErrorCodes.ValidationError,
            validation.Errors
                .GroupBy(e => string.IsNullOrEmpty(e.PropertyName) ? "request" : char.ToLowerInvariant(e.PropertyName[0]) + e.PropertyName[1..])
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))),
        _ => (StatusCodes.Status500InternalServerError, ApiErrorResponse.Fail(NotificationMessages.UnexpectedError, CommonErrorCodes.UnexpectedError))
    };
}
