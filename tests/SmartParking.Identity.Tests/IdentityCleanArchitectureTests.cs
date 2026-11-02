using Grpc.Core;
using Grpc.Core.Interceptors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Identity.API.Controllers.Base;
using SmartParking.Identity.API.Middlewares;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Shared.Grpc.Interceptors;
using System.IO;

namespace SmartParking.Identity.Tests;

/// <summary>
/// Functional tests for Clean Architecture infrastructure components in SmartParking.Identity.
/// </summary>
public class IdentityCleanArchitectureTests
{
    private class TestApiController : ApiControllerBase
    {
        public TestApiController(ISender sender) : base(sender) { }
        public ISender GetSender() => Sender;
    }

    [Fact]
    public void ApiControllerBase_ShouldExposeSender()
    {
        var senderMock = new Mock<ISender>();
        var controller = new TestApiController(senderMock.Object);
        controller.GetSender().Should().Be(senderMock.Object);
    }

    [Fact]
    public void ErrorExceptionHandler_ShouldMapExceptionsCorrectly()
    {
        var handler = new ErrorExceptionHandler();

        var (status1, msg1) = handler.HandleException(new NotFoundException("404", "Id", "Not found"));
        status1.Should().Be(404);
        msg1.ErrorDetails.Should().Contain(d => d.ErrorMessage == "Not found");

        var (status2, _) = handler.HandleException(new KeyNotFoundException("Key missing"));
        status2.Should().Be(404);

        // An untyped InvalidOperationException is a server fault: the status no longer depends on its text
        var (status3, _) = handler.HandleException(new InvalidOperationException("Invalid operation"));
        status3.Should().Be(500);

        var (status4, _) = handler.HandleException(new Exception("Generic error"));
        status4.Should().Be(500);
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenNoException_ShouldCallNext()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        bool nextCalled = false;

        await middleware.InvokeAsync(context, ctx =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenExceptionOccurs_ShouldReturnJsonError()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, ctx =>
        {
            throw new NotFoundException("404", "Id", "User usr-999 not found");
        });

        context.Response.StatusCode.Should().Be(404);
        context.Response.ContentType.Should().Contain("application/json");

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var responseText = await reader.ReadToEndAsync();
        responseText.Should().Contain("User usr-999 not found");
    }

    [Fact]
    public async Task GrpcClientExceptionInterceptor_WhenCallSucceeds_ShouldReturnResponse()
    {
        var loggerMock = new Mock<ILogger<GrpcClientExceptionInterceptor>>();
        var interceptor = new GrpcClientExceptionInterceptor(loggerMock.Object);

        var method = new Method<string, string>(
            MethodType.Unary,
            "TestService",
            "TestMethod",
            Marshallers.StringMarshaller,
            Marshallers.StringMarshaller);

        var context = new ClientInterceptorContext<string, string>(method, "localhost", new CallOptions());

        var call = interceptor.AsyncUnaryCall(
            "request",
            context,
            (req, ctx) =>
            {
                var responseTask = Task.FromResult("response");
                return new AsyncUnaryCall<string>(
                    responseTask,
                    Task.FromResult(new Metadata()),
                    () => Status.DefaultSuccess,
                    () => new Metadata(),
                    () => { });
            });

        var response = await call.ResponseAsync;
        response.Should().Be("response");
    }

    [Fact]
    public async Task GrpcClientExceptionInterceptor_WhenCallFailsWithRpcException_ShouldRethrow()
    {
        var loggerMock = new Mock<ILogger<GrpcClientExceptionInterceptor>>();
        var interceptor = new GrpcClientExceptionInterceptor(loggerMock.Object);

        var method = new Method<string, string>(
            MethodType.Unary,
            "TestService",
            "TestMethod",
            Marshallers.StringMarshaller,
            Marshallers.StringMarshaller);

        var context = new ClientInterceptorContext<string, string>(method, "localhost", new CallOptions());

        var call = interceptor.AsyncUnaryCall(
            "request",
            context,
            (req, ctx) =>
            {
                var responseTask = Task.FromException<string>(new RpcException(new Status(StatusCode.NotFound, "Not Found")));
                return new AsyncUnaryCall<string>(
                    responseTask,
                    Task.FromResult(new Metadata()),
                    () => new Status(StatusCode.NotFound, "Not Found"),
                    () => new Metadata(),
                    () => { });
            });

        var act = async () => await call.ResponseAsync;
        await act.Should().ThrowAsync<RpcException>();
    }
}
