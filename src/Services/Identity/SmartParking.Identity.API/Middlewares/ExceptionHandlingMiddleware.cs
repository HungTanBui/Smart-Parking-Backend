using System.Net;
using System.Text.Json;
using FluentValidation;
using SmartParking.Identity.API.Models;

namespace SmartParking.Identity.API.Middlewares;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";

        switch (exception)
        {
            case ValidationException validationException:
            {
                context.Response.StatusCode = (int)HttpStatusCode.BadRequest;

                var errors = validationException.Errors
                    .GroupBy(e => ToCamelCase(e.PropertyName))
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(e => e.ErrorMessage).ToArray()
                    );

                var response = ApiResponse.FailureResult("Validation failed.", errors);
                await context.Response.WriteAsync(JsonSerializer.Serialize(response, SerializerOptions), context.RequestAborted);
                break;
            }

            case KeyNotFoundException keyNotFoundException:
            {
                context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                var response = ApiResponse.FailureResult(keyNotFoundException.Message);
                await context.Response.WriteAsync(JsonSerializer.Serialize(response, SerializerOptions), context.RequestAborted);
                break;
            }

            case InvalidOperationException invalidOperationException:
            {
                int statusCode;
                var msg = invalidOperationException.Message;

                if (msg.Contains("already in use", StringComparison.OrdinalIgnoreCase) ||
                    msg.Contains("already exists", StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = (int)HttpStatusCode.Conflict;
                }
                else if (msg.Equals(SmartParking.Identity.Application.Common.Constants.AuthMessages.InvalidCredentials, StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = (int)HttpStatusCode.Unauthorized;
                }
                else if (msg.Equals(SmartParking.Identity.Application.Common.Constants.AuthMessages.EmailNotVerified, StringComparison.OrdinalIgnoreCase) ||
                         msg.Equals(SmartParking.Identity.Application.Common.Constants.AuthMessages.AccountDeactivated, StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = (int)HttpStatusCode.Forbidden;
                }
                else
                {
                    statusCode = (int)HttpStatusCode.BadRequest;
                }

                context.Response.StatusCode = statusCode;
                var response = ApiResponse.FailureResult(msg);
                await context.Response.WriteAsync(JsonSerializer.Serialize(response, SerializerOptions), context.RequestAborted);
                break;
            }

            default:
            {
                _logger.LogError(exception, "An unhandled exception occurred.");
                context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;

                var response = ApiResponse.FailureResult("An unexpected error occurred. Please try again later.");
                await context.Response.WriteAsync(JsonSerializer.Serialize(response, SerializerOptions), context.RequestAborted);
                break;
            }
        }
    }

    private static string ToCamelCase(string str)
    {
        if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
            return str;

        return char.ToLowerInvariant(str[0]) + str[1..];
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}
