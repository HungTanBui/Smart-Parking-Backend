using System.Net;
using System.Text.Json;
using FluentValidation;
using SmartParking.Vehicle.API.DTOs;

namespace SmartParking.Vehicle.API.Middlewares;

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

        int statusCode;
        string message;

        switch (exception)
        {
            case ValidationException validationException:
            {
                statusCode = (int)HttpStatusCode.BadRequest;
                message = validationException.Errors.FirstOrDefault()?.ErrorMessage
                    ?? "Dữ liệu không hợp lệ.";
                break;
            }

            case KeyNotFoundException keyNotFoundException:
            {
                statusCode = (int)HttpStatusCode.NotFound;
                message = keyNotFoundException.Message;
                break;
            }

            case UnauthorizedAccessException unauthorizedAccessException:
            {
                statusCode = (int)HttpStatusCode.Forbidden;
                message = unauthorizedAccessException.Message;
                break;
            }

            case InvalidOperationException invalidOperationException:
            {
                statusCode = (int)HttpStatusCode.BadRequest;
                message = invalidOperationException.Message;
                break;
            }

            case ArgumentException argumentException:
            {
                statusCode = (int)HttpStatusCode.BadRequest;
                message = argumentException.Message;
                break;
            }

            default:
            {
                _logger.LogError(exception, "Unhandled exception occurred in Vehicle Service: {Message}", exception.Message);
                statusCode = (int)HttpStatusCode.InternalServerError;
                message = "Đã xảy ra lỗi trong quá trình xử lý yêu cầu.";
                break;
            }
        }

        context.Response.StatusCode = statusCode;

        var response = new ApiResponse
        {
            Status = statusCode,
            Success = false,
            Message = message
        };

        var json = JsonSerializer.Serialize(response, SerializerOptions);
        await context.Response.WriteAsync(json);
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}
