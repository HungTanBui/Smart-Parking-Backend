using System.Text.Encodings.Web;
using System.Text.Json;

namespace SmartParking.Workforce.API.Middlewares
{
    /// <summary>
    /// Turns any unhandled exception into the team's JSON error envelope (status code from <see cref="ErrorExceptionHandler"/>)
    /// and logs it. Registered as a transient <see cref="IMiddleware"/>, so the logger comes from DI.
    /// </summary>
    /// <param name="logger">Logger for unhandled exceptions.</param>
    public class ExceptionHandlingMiddleware(ILogger<ExceptionHandlingMiddleware> logger) : IMiddleware
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>
        /// Runs the rest of the pipeline and writes an error response when it throws.
        /// </summary>
        /// <param name="context">The HTTP context.</param>
        /// <param name="next">The next middleware.</param>
        /// <returns>A task that completes when the response is written.</returns>
        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            try
            {
                await next(context);
            }
            catch (Exception ex)
            {
                await HandleException(context, ex);
            }
        }

        /// <summary>
        /// Logs the exception and writes the JSON error envelope with the mapped status code.
        /// </summary>
        /// <param name="context">The HTTP context.</param>
        /// <param name="ex">The exception.</param>
        /// <returns>A task that completes when the response is written.</returns>
        private Task HandleException(HttpContext context, Exception ex)
        {
            logger.LogError(ex, "An unhandled exception occurred: {Message}", ex.Message);

            var (status, errorMessage) = new ErrorExceptionHandler().HandleException(ex);
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = status;
            return context.Response.WriteAsync(JsonSerializer.Serialize(errorMessage, JsonOptions), context.RequestAborted);
        }
    }
}
