using SmartParking.Shared.Contracts.Errors;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SmartParking.Workforce.API.Middlewares
{
    /// <summary>
    /// Exception handling middleware following Project.CleanArchitecture template.
    /// Serializes standard error envelopes using System.Text.Json.
    /// </summary>
    /// <seealso cref="Microsoft.AspNetCore.Http.IMiddleware" />
    public class ExceptionHandlingMiddleware : IMiddleware
    {
        private readonly RequestDelegate? _next;
        private readonly ILogger<ExceptionHandlingMiddleware>? _logger;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public ExceptionHandlingMiddleware()
        {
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
            if (_next == null)
            {
                return;
            }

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
                logger.LogError(ex, "An unhandled exception occurred: {Message}", ex.Message);
            }

            var exceptionHandle = new ErrorExceptionHandler();
            var (status, errorMessage) = exceptionHandle.HandleException(ex);

            string result = JsonSerializer.Serialize(errorMessage, JsonOptions);
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = status;

            return context.Response.WriteAsync(result, context.RequestAborted);
        }
    }
}
