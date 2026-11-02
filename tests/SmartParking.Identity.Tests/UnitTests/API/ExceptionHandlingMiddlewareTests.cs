using System.Net;
using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.API.Middlewares;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Tests.UnitTests.API;

public class ExceptionHandlingMiddlewareTests
{
    private readonly Mock<ILogger<ExceptionHandlingMiddleware>> _loggerMock = new();

    private DefaultHttpContext CreateHttpContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<string> ReadResponseBodyAsync(HttpContext context)
    {
        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync();
    }

    [Fact]
    public async Task InvokeAsync_WhenNoException_ShouldCallNextDelegate()
    {
        var context = CreateHttpContext();
        var nextCalled = false;
        RequestDelegate next = ctx =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        };

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_WhenValidationException_ShouldReturnBadRequestWithErrors()
    {
        var context = CreateHttpContext();
        var failures = new List<ValidationFailure>
        {
            new("Email", "Email is invalid"),
            new("Password", "Password is required")
        };
        RequestDelegate next = _ => throw new ValidationException(failures);

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.BadRequest);
        var body = await ReadResponseBodyAsync(context);
        body.Should().Contain(CommonMessages.ValidationFailed);
        body.Should().Contain("email");
        body.Should().Contain("password");
    }

    [Fact]
    public async Task InvokeAsync_WhenKeyNotFoundException_ShouldReturnNotFound()
    {
        var context = CreateHttpContext();
        RequestDelegate next = _ => throw new KeyNotFoundException("User not found");

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.NotFound);
        var body = await ReadResponseBodyAsync(context);
        body.Should().Contain("User not found");
    }

    [Theory]
    [InlineData("Email is already in use", (int)HttpStatusCode.BadRequest)]
    [InlineData("Record already exists", (int)HttpStatusCode.BadRequest)]
    [InlineData(AuthMessages.InvalidCredentials, (int)HttpStatusCode.Unauthorized)]
    [InlineData(AuthMessages.EmailNotVerified, (int)HttpStatusCode.Forbidden)]
    [InlineData(AuthMessages.AccountDeactivated, (int)HttpStatusCode.Forbidden)]
    [InlineData("Some other bad operation", (int)HttpStatusCode.BadRequest)]
    public async Task InvokeAsync_WhenInvalidOperationException_ShouldReturnExpectedStatusCode(string message, int expectedStatusCode)
    {
        var context = CreateHttpContext();
        RequestDelegate next = _ => throw new InvalidOperationException(message);

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(expectedStatusCode);
        var body = await ReadResponseBodyAsync(context);
        body.Should().Contain(message);
    }

    [Fact]
    public async Task InvokeAsync_WhenGenericException_ShouldReturnInternalServerError()
    {
        var context = CreateHttpContext();
        RequestDelegate next = _ => throw new Exception("Database failure");

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.InternalServerError);
        var body = await ReadResponseBodyAsync(context);
        body.Should().Contain(CommonMessages.UnexpectedError);
    }
}
