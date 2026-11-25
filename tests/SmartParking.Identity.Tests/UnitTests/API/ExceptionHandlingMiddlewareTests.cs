using System.Net;
using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.API.Middlewares;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;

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

    public static TheoryData<Exception, int, string> TypedExceptions => new()
    {
        { new UnauthorizedException(ErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials), (int)HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials },
        { new ForbiddenException(ErrorCodes.EmailNotVerified, AuthMessages.EmailNotVerified), (int)HttpStatusCode.Forbidden, ErrorCodes.EmailNotVerified },
        { new NotFoundException(ErrorCodes.UserNotFound, AuthMessages.UserNotFound), (int)HttpStatusCode.NotFound, ErrorCodes.UserNotFound },
        // The team allows only 400/401/403/404/500 for errors, so conflicts and limits are 400 told apart by errorCode
        { new ConflictException(ErrorCodes.EmailAlreadyInUse, AuthMessages.EmailAlreadyInUse), (int)HttpStatusCode.BadRequest, ErrorCodes.EmailAlreadyInUse },
        { new BusinessRuleException(ErrorCodes.VerificationCodeInvalidOrExpired, AuthMessages.VerificationCodeInvalidOrExpired), (int)HttpStatusCode.BadRequest, ErrorCodes.VerificationCodeInvalidOrExpired },
        { new TooManyRequestsException(ErrorCodes.AccountLocked, "Locked."), (int)HttpStatusCode.BadRequest, ErrorCodes.AccountLocked },
        { new ServiceUnavailableException(ErrorCodes.GoogleNotConfigured, AuthMessages.GoogleLoginNotConfigured), (int)HttpStatusCode.InternalServerError, ErrorCodes.GoogleNotConfigured },
    };

    [Theory]

    [MemberData(nameof(TypedExceptions))]
    public async Task InvokeAsync_WhenTypedException_ShouldReturnItsStatusAndErrorCode(Exception exception, int expectedStatusCode, string expectedErrorCode)
    {
        var context = CreateHttpContext();
        RequestDelegate next = _ => throw exception;

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(expectedStatusCode);
        using var json = JsonDocument.Parse(await ReadResponseBodyAsync(context));
        json.RootElement.GetProperty("errorCode").GetString().Should().Be(expectedErrorCode);
        json.RootElement.GetProperty("message").GetString().Should().Be(exception.Message);
    }

    [Theory]
    [InlineData("Email is already in use")]
    [InlineData(AuthMessages.InvalidCredentials)]
    [InlineData(AuthMessages.AccountDeactivated)]
    public async Task InvokeAsync_WhenUntypedInvalidOperationException_ShouldReturn500WithoutGuessingFromText(string message)

    {
        var context = CreateHttpContext();
        RequestDelegate next = _ => throw new InvalidOperationException(message);

        var middleware = new ExceptionHandlingMiddleware(next, _loggerMock.Object);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.InternalServerError);
        var body = await ReadResponseBodyAsync(context);
        body.Should().Contain(ErrorCodes.UnexpectedError);
        body.Should().NotContain(message);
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
