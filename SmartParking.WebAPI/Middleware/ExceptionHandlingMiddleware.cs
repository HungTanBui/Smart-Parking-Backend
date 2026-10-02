using System.Net;
using System.Text.Json;
using SmartParking.Application.Common.Enums;
using SmartParking.Application.Common.Models.Exceptions;

namespace SmartParking.WebAPI.Middleware;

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
            _logger.LogError(ex, "An unhandled exception occurred: {Message}", ex.Message);
            await HandleExceptionAsync(context, ex);
        }
    }

    private static async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";

        var (statusCode, errorCode, message) = exception switch
        {
            AppException appEx => ((int)appEx.StatusCode, appEx.ErrorCode, appEx.Message),
            ArgumentException argEx => ((int)HttpStatusCode.BadRequest, ErrorCode.ValidationError, argEx.Message),
            _ => ((int)HttpStatusCode.InternalServerError, ErrorCode.UnknownError, "Internal Server Error.")
        };

        context.Response.StatusCode = statusCode;

        var response = new
        {
            status = statusCode,
            errorCode,
            message,
            timestamp = DateTime.UtcNow
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(response));
    }
}
