using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace SmartParking.Session.API.Middlewares;

/// <summary>
/// Exception handling middleware following Clean Architecture template.
/// </summary>
public class ExceptionHandlingMiddleware : IMiddleware
{
    private readonly RequestDelegate? _next;
    private readonly ILogger<ExceptionHandlingMiddleware>? _logger;

    public ExceptionHandlingMiddleware()
    {
    }

    public ExceptionHandlingMiddleware(ILogger<ExceptionHandlingMiddleware> logger)
    {
        _logger = logger;
    }

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleException(context, ex, _logger);
        }
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (_next == null) return;
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleException(context, ex, _logger);
        }
    }

    private static Task HandleException(HttpContext context, Exception ex, ILogger? logger = null)
    {
        if (logger != null && logger.IsEnabled(LogLevel.Error))
        {
            logger.LogError(ex, "An unhandled exception occurred in Session Service: {Message}", ex.Message);
        }

        var exceptionHandle = new ErrorExceptionHandler();
        var (status, errorMessage) = exceptionHandle.HandleException(ex);

        var settings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };
        string result = JsonConvert.SerializeObject(errorMessage, settings);
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = status;

        return context.Response.WriteAsync(result, context.RequestAborted);
    }
}
