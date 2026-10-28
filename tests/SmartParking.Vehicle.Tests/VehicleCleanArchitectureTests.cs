using MediatR;
using Microsoft.AspNetCore.Http;
using Moq;
using SmartParking.Vehicle.API.Controllers.Base;
using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application.Common.Models.Exceptions;
using System.IO;

namespace SmartParking.Vehicle.Tests;

/// <summary>
/// Functional unit tests for Clean Architecture infrastructure components in SmartParking.Vehicle.
/// </summary>
public class VehicleCleanArchitectureTests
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
            throw new NotFoundException("404", "Id", "Vehicle veh-999 not found");
        });

        context.Response.StatusCode.Should().Be(404);
        context.Response.ContentType.Should().Contain("application/json");

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var responseText = await reader.ReadToEndAsync();
        responseText.Should().Contain("Vehicle veh-999 not found");
    }
}
