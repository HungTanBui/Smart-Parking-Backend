using System.Text.Encodings.Web;
using System.Text.Json;

namespace SmartParking.Payment.API.Middlewares;

/// <summary>
/// Global exception handling middleware for Payment API following Clean Architecture template.
/// Catches unhandled exceptions, maps them via ErrorExceptionHandler, and writes standard JSON error envelopes.
/// </summary>
public class ExceptionHandlingMiddleware : IMiddleware
{
    private readonly RequestDelegate? _next;
    private readonly ILogger<ExceptionHandlingMiddleware>? _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Default constructor.
    /// </summary>
    public ExceptionHandlingMiddleware()
    {
    }

    /// <summary>
    /// Initializes a new instance of ExceptionHandlingMiddleware with logger.
    /// </summary>
    /// <param name="logger">Logger instance.</param>
    public ExceptionHandlingMiddleware(ILogger<ExceptionHandlingMiddleware> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Initializes a new instance with RequestDelegate and logger.
    /// </summary>
    /// <param name="next">Next middleware delegate.</param>
    /// <param name="logger">Logger instance.</param>
    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// Executes the middleware in the request processing pipeline.
    /// </summary>
    /// <param name="context">Http context.</param>
    /// <param name="next">Next request delegate.</param>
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

    /// <summary>
    /// Single parameter invocation overload for ASP.NET Core pipeline.
    /// </summary>
    /// <param name="context">Http context.</param>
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
            logger.LogError(ex, "An unhandled exception occurred in Payment Service: {Message}", ex.Message);
        }

        var exceptionHandler = new ErrorExceptionHandler();
        var (status, errorMessage) = exceptionHandler.HandleException(ex);

        string result = JsonSerializer.Serialize(errorMessage, JsonOptions);
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = status;

        return context.Response.WriteAsync(result, context.RequestAborted);
    }
}
