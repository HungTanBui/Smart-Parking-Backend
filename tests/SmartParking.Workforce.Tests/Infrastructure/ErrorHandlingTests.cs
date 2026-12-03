using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Workforce.API.Middlewares;
using SmartParking.Workforce.Application.Common.Constants;
using SmartParking.Workforce.Application.Common.Exceptions;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// The Workforce error envelope: every exception type maps to the team's status codes and error codes.
/// </summary>
public class ErrorHandlingTests
{
    private readonly ErrorExceptionHandler _handler = new();

    /// <summary>An app error that points at one field, like a validator message would.</summary>
    private sealed class FieldError(string message) : Exception(message), IAppError
    {
        /// <inheritdoc />
        public ErrorKind Kind => ErrorKind.BadRequest;

        /// <inheritdoc />
        public string ErrorCode => CommonErrorCodes.BadRequest;

        /// <inheritdoc />
        public string? ErrorField => "StaffUserId";
    }

    /// <summary>Named like EF Core's exception: the handler matches database write errors by type name.</summary>
    private sealed class DbUpdateException() : Exception("db");

    /// <summary>Named like EF Core's concurrency exception.</summary>
    private sealed class DbUpdateConcurrencyException() : Exception("concurrency");

    /// <summary>
    /// App errors keep their message and code; a field error is reported under the camel-cased field.
    /// </summary>
    [Fact]
    public void AppErrors_UseTheirKindCodeAndField()
    {
        var (status, error) = _handler.HandleException(new FieldError("Nhân viên không hợp lệ."));
        status.Should().Be(StatusCodes.Status400BadRequest);
        error.ErrorCode.Should().Be(CommonErrorCodes.BadRequest);
        error.Errors.Should().ContainKey("staffUserId").WhoseValue.Should().Equal("Nhân viên không hợp lệ.");

        var (forbidden, forbiddenError) = _handler.HandleException(new ForbiddenException("Không có quyền."));
        forbidden.Should().Be(StatusCodes.Status403Forbidden);
        forbiddenError.Errors.Should().BeNull();
        forbiddenError.Message.Should().Be("Không có quyền.");
    }

    /// <summary>
    /// Validation errors are grouped by camel-cased property; other framework errors map by type.
    /// </summary>
    [Fact]
    public void FrameworkAndPersistenceErrors_MapByType()
    {
        var validation = new ValidationException(new[]
        {
            new ValidationFailure("FromDate", "Bắt buộc."),
            new ValidationFailure("FromDate", "Sai định dạng."),
            new ValidationFailure("reason", "Quá dài."),
        });
        var (vStatus, vError) = _handler.HandleException(validation);
        vStatus.Should().Be(StatusCodes.Status400BadRequest);
        vError.ErrorCode.Should().Be(CommonErrorCodes.ValidationError);
        vError.Message.Should().Be(CommonMessages.ValidationFailed);
        vError.Errors!["fromDate"].Should().Equal("Bắt buộc.", "Sai định dạng.");
        vError.Errors["reason"].Should().Equal("Quá dài.");

        var (nfStatus, nfError) = _handler.HandleException(new KeyNotFoundException("Không thấy ca."));
        nfStatus.Should().Be(StatusCodes.Status404NotFound);
        nfError.ErrorCode.Should().Be(CommonErrorCodes.NotFound);
        nfError.Message.Should().Be("Không thấy ca.");

        var (dupStatus, dupError) = _handler.HandleException(new UniqueConstraintViolationException(new InvalidOperationException()));
        dupStatus.Should().Be(StatusCodes.Status400BadRequest);
        dupError.ErrorCode.Should().Be(CommonErrorCodes.Conflict);

        foreach (var dbError in new Exception[] { new DbUpdateException(), new DbUpdateConcurrencyException() })
        {
            var (dbStatus, dbMessage) = _handler.HandleException(dbError);
            dbStatus.Should().Be(StatusCodes.Status400BadRequest);
            dbMessage.Message.Should().Be(CommonMessages.DatabaseOperationFailed);
            dbMessage.ErrorCode.Should().Be(CommonErrorCodes.BadRequest);
        }

        var (status, error) = _handler.HandleException(new InvalidOperationException("secret detail"));
        status.Should().Be(StatusCodes.Status500InternalServerError);
        error.Message.Should().Be(CommonMessages.UnexpectedError).And.NotContain("secret");
        error.ErrorCode.Should().Be(CommonErrorCodes.UnexpectedError);
    }

    /// <summary>
    /// Only a leading capital is lowered; empty and already camel-cased names are kept.
    /// </summary>
    [Theory]
    [InlineData("StaffUserId", "staffUserId")]
    [InlineData("reason", "reason")]
    [InlineData("", "")]
    public void ToCamelCase_LowersOnlyALeadingCapital(string input, string expected) =>
        ErrorExceptionHandler.ToCamelCase(input).Should().Be(expected);

    /// <summary>
    /// The middleware lets a working request through untouched.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Middleware_PassesASuccessfulRequestThrough()
    {
        var context = new DefaultHttpContext();
        var called = false;

        await new ExceptionHandlingMiddleware(NullLogger<ExceptionHandlingMiddleware>.Instance)
            .InvokeAsync(context, _ => { called = true; return Task.CompletedTask; });

        called.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// A thrown exception is logged and written as the JSON envelope with the mapped status code.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Middleware_LogsAndWritesTheErrorEnvelope()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var logger = new RecordingLogger();

        await new ExceptionHandlingMiddleware(logger)
            .InvokeAsync(context, _ => throw new ConflictException("Ca đã có người."));

        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        context.Response.ContentType.Should().Be("application/json");
        context.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(context.Response.Body);
        json.RootElement.GetProperty("success").GetBoolean().Should().BeFalse();
        json.RootElement.GetProperty("message").GetString().Should().Be("Ca đã có người.");
        json.RootElement.GetProperty("errorCode").GetString().Should().Be(CommonErrorCodes.Conflict);
        logger.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictException>();
    }

    /// <summary>Keeps the exceptions logged at error level.</summary>
    private sealed class RecordingLogger : ILogger<ExceptionHandlingMiddleware>
    {
        /// <summary>Gets the logged exceptions.</summary>
        public List<Exception?> Errors { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors.Add(exception);
            }
        }
    }
}
