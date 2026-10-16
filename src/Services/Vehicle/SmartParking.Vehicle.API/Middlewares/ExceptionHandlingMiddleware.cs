using System.Text.Json;
using FluentValidation;
using SmartParking.Vehicle.API.DTOs;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;

namespace SmartParking.Vehicle.API.Middlewares;

/// <summary>
/// Maps exceptions to HTTP status by exception TYPE (no message matching):
/// ValidationException -> 400 (+ errors), BusinessRuleException -> 400, NotFoundException -> 404,
/// ConflictException -> 409, UnprocessableException -> 422, ServiceUnavailableException -> 503, anything else -> 500.
/// </summary>
public class ExceptionHandlingMiddleware
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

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
        int statusCode;
        ApiResponse response;

        switch (exception)
        {
            case ValidationException validationException:
            {
                var errors = validationException.Errors
                    .GroupBy(e => ToCamelCase(e.PropertyName))
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

                // Top-level message = first error, so clients can show it directly
                var message = validationException.Errors.FirstOrDefault()?.ErrorMessage ?? VehicleMessages.ValidationFailed;
                statusCode = StatusCodes.Status400BadRequest;
                response = ApiResponse.FailureResult(message, errors);
                break;
            }

            case BusinessRuleException:
                statusCode = StatusCodes.Status400BadRequest;
                response = ApiResponse.FailureResult(exception.Message);
                break;

            case NotFoundException:
                statusCode = StatusCodes.Status404NotFound;
                response = ApiResponse.FailureResult(exception.Message);
                break;

            case ConflictException:
                statusCode = StatusCodes.Status409Conflict;
                response = ApiResponse.FailureResult(exception.Message);
                break;

            case UnprocessableException:
                statusCode = StatusCodes.Status422UnprocessableEntity;
                response = ApiResponse.FailureResult(exception.Message);
                break;

            case ServiceUnavailableException:
                statusCode = StatusCodes.Status503ServiceUnavailable;
                response = ApiResponse.FailureResult(exception.Message);
                break;

            default:
                _logger.LogError(exception, "Unhandled exception occurred in Vehicle Service.");
                statusCode = StatusCodes.Status500InternalServerError;
                response = ApiResponse.FailureResult(VehicleMessages.UnexpectedError);
                break;
        }

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(response, SerializerOptions));
    }

    private static string ToCamelCase(string str)
    {
        if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
            return str;

        return char.ToLowerInvariant(str[0]) + str[1..];
    }
}
