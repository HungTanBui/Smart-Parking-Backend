using System.Text.Json;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Booking.API.Grpc;
using SmartParking.Booking.API.Middlewares;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Models.Exceptions;
using Xunit;

namespace SmartParking.Booking.Tests.API;

public class MiddlewaresTests
{
    [Fact]
    public async Task ExceptionHandlingMiddleware_ShouldCatchException_AndWriteJsonResponse()
    {
        var loggerMock = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var middleware = new ExceptionHandlingMiddleware(loggerMock.Object);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        RequestDelegate next = (ctx) => throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);

        await middleware.InvokeAsync(context, next);

        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        context.Response.ContentType.Should().Contain("application/json");

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        var error = JsonSerializer.Deserialize<ErrorMessage>(json, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        error.Should().NotBeNull();
        error!.Success.Should().BeFalse();
        error.ErrorCode.Should().Be(ErrorCodes.CODE_NOT_FOUND);
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_ConstructorWithNext_ShouldInvoke()
    {
        var loggerMock = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var called = false;
        RequestDelegate next = (ctx) =>
        {
            called = true;
            return Task.CompletedTask;
        };

        var middleware = new ExceptionHandlingMiddleware(next, loggerMock.Object);
        var context = new DefaultHttpContext();

        await middleware.InvokeAsync(context);

        called.Should().BeTrue();
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_ConstructorWithNext_ShouldCatchAndHandle()
    {
        var loggerMock = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        RequestDelegate next = (ctx) => throw new BusinessRuleException("Violation", "TEST_ERR");

        var middleware = new ExceptionHandlingMiddleware(next, loggerMock.Object);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_EmptyConstructor_And_NullNext_ShouldReturnImmediately()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_WithNullLogger_ShouldHandleGracefully()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        RequestDelegate next = (ctx) => throw new InvalidOperationException("Failed");

        await middleware.InvokeAsync(context, next);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public void ErrorExceptionHandler_ShouldHandleVariousExceptions()
    {
        var handler = new ErrorExceptionHandler();

        // KeyNotFoundException with empty message
        var (statusKey, msgKey) = handler.HandleException(new KeyNotFoundException(""));
        statusKey.Should().Be(StatusCodes.Status404NotFound);
        msgKey.Message.Should().Be(ErrorCodes.MSG_RESERVATION_NOT_FOUND);

        // 1. ValidationException
        var valEx = new ValidationException(new List<ValidationFailure>
        {
            new("PlateNumber", "Plate is required")
        });
        var (status1, msg1) = handler.HandleException(valEx);
        status1.Should().Be(StatusCodes.Status400BadRequest);
        msg1.ErrorCode.Should().Be(ErrorCodes.CODE_VALIDATION_FAILED);
        msg1.Errors.Should().ContainKey("plateNumber");

        // 2. NotFoundException
        var notFoundEx = new NotFoundException("Not found", ErrorCodes.CODE_NOT_FOUND);
        var (status2, msg2) = handler.HandleException(notFoundEx);
        status2.Should().Be(StatusCodes.Status404NotFound);
        msg2.ErrorCode.Should().Be(ErrorCodes.CODE_NOT_FOUND);

        // 3. KeyNotFoundException
        var keyNotFoundEx = new KeyNotFoundException("Missing key");
        var (status3, msg3) = handler.HandleException(keyNotFoundEx);
        status3.Should().Be(StatusCodes.Status404NotFound);

        // 4. UniqueConstraintViolationException
        var uniqEx = new UniqueConstraintViolationException(new Exception("Duplicate slot hold"));
        var (status4, msg4) = handler.HandleException(uniqEx);
        status4.Should().Be(StatusCodes.Status409Conflict, "a duplicate is a conflict with the current state (Owner 17/11)");
        msg4.ErrorCode.Should().Be(ErrorCodes.CODE_CONFLICT);

        // 5. ConflictException
        var conflictEx = new ConflictException("Conflict detected", "SLOT_CONFLICT");
        var (status5, msg5) = handler.HandleException(conflictEx);
        status5.Should().Be(StatusCodes.Status409Conflict); // ConflictException is ErrorKind.Conflict (Owner 17/11)
        msg5.ErrorCode.Should().Be("SLOT_CONFLICT");

        // 6. BusinessRuleException
        var bizEx = new BusinessRuleException("Rule failed", "BIZ_ERR");
        var (status6, msg6) = handler.HandleException(bizEx);
        status6.Should().Be(StatusCodes.Status400BadRequest);
        msg6.ErrorCode.Should().Be("BIZ_ERR");

        // 7. UnauthorizedException
        var unauthEx = new UnauthorizedException("Forbidden access");
        var (status7, msg7) = handler.HandleException(unauthEx);
        status7.Should().Be(StatusCodes.Status401Unauthorized);

        // 8. ServiceUnavailableException
        var unavailEx = new ServiceUnavailableException("Service down");
        var (status8, msg8) = handler.HandleException(unavailEx);
        status8.Should().Be(StatusCodes.Status500InternalServerError); // ServiceUnavailableException is ErrorKind.ServerError

        // 9. ConcurrencyException
        var concEx = new ConcurrencyException("Concurrent update");
        var (status9, msg9) = handler.HandleException(concEx);
        status9.Should().Be(StatusCodes.Status409Conflict); // ConcurrencyException derives from ConflictException

        // 10. DbUpdateException
        var dbEx = new DbUpdateException("DB write failed");
        var (status10, msg10) = handler.HandleException(dbEx);
        status10.Should().Be(StatusCodes.Status400BadRequest);
        msg10.ErrorCode.Should().Be(ErrorCodes.CODE_CONFLICT);

        // 11. Generic Exception
        var genEx = new InvalidOperationException("Something unexpected");
        var (status11, msg11) = handler.HandleException(genEx);
        status11.Should().Be(StatusCodes.Status500InternalServerError);
        msg11.ErrorCode.Should().Be(ErrorCodes.CODE_UNEXPECTED_ERROR);
    }

    [Fact]
    public async Task InternalPortInterceptor_ShouldAllowCallsOnGrpcPort_AndRejectOthers()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:gRpc:Url"] = "http://0.0.0.0:5108"
            })
            .Build();

        var interceptor = new InternalPortInterceptor(config);

        // 1. Success on port 5108
        var httpContextOk = new DefaultHttpContext();
        httpContextOk.Connection.LocalPort = 5108;
        var serverCallContextOk = TestServerCallContext.Create(httpContextOk);

        var okResult = await interceptor.UnaryServerHandler("request", serverCallContextOk, (req, ctx) => Task.FromResult("response"));
        okResult.Should().Be("response");

        // 2. Reject on mismatched port (e.g. 5008 REST port)
        var httpContextFail = new DefaultHttpContext();
        httpContextFail.Connection.LocalPort = 5008;
        var serverCallContextFail = TestServerCallContext.Create(httpContextFail);

        var act = async () => await interceptor.UnaryServerHandler("request", serverCallContextFail, (req, ctx) => Task.FromResult("response"));
        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.PermissionDenied);

        // 3. Fallback to default port 5108 when config missing
        var emptyConfig = new ConfigurationBuilder().Build();
        var defaultInterceptor = new InternalPortInterceptor(emptyConfig);
        var defaultResult = await defaultInterceptor.UnaryServerHandler("request", serverCallContextOk, (req, ctx) => Task.FromResult("response"));
        defaultResult.Should().Be("response");
    }

    private class TestServerCallContext : ServerCallContext
    {
        private readonly HttpContext _httpContext;
        private readonly IDictionary<object, object> _userState = new Dictionary<object, object>();

        private TestServerCallContext(HttpContext httpContext)
        {
            _httpContext = httpContext;
            _userState["__HttpContext"] = httpContext;
        }

        public static ServerCallContext Create(HttpContext httpContext)
        {
            var ctx = new TestServerCallContext(httpContext);
            return ctx;
        }

        protected override string MethodCore => "TestMethod";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => null!;
        protected override IDictionary<object, object> UserStateCore => _userState;
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
