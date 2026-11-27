using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.API.Middlewares;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Tests for <see cref="ExceptionHandlingMiddleware"/>.
/// </summary>
public class ExceptionHandlingMiddlewareTests
{
    /// <summary>
    /// Verifies <see cref="ExceptionHandlingMiddleware"/> logs unhandled exceptions when error logging is enabled.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenErrorLoggingEnabled_LogsError()
    {
        var loggerMock = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        loggerMock.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);

        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException("Boom"),
            loggerMock.Object);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
