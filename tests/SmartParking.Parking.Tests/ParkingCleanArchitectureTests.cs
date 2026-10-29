using MediatR;
using Microsoft.AspNetCore.Http;
using Moq;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Middlewares;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using System.IO;

namespace SmartParking.Parking.Tests;

/// <summary>
/// Functional tests for Clean Architecture infrastructure components in SmartParking.Parking.
/// </summary>
public class ParkingCleanArchitectureTests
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
            throw new NotFoundException("404", "Id", "Slot A-99 not found");
        });

        context.Response.StatusCode.Should().Be(404);
        context.Response.ContentType.Should().Contain("application/json");

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var responseText = await reader.ReadToEndAsync();
        responseText.Should().Contain("Slot A-99 not found");
    }
}
