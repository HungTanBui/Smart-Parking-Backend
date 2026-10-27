using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Middlewares;
using SmartParking.Parking.Application;
using SmartParking.Parking.Application.Common.Enums;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Enums;
using System.IO;

namespace SmartParking.Parking.Tests;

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
    public void Resources_Properties_ReturnExpectedValues()
    {
        Resources.CommonErrorMessage.Should().NotBeNullOrEmpty();
        Resources.DbUpdateExceptionMessage.Should().NotBeNullOrEmpty();
        Resources.NotImplementedExceptionMessage.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void ErrorMessage_And_NotFoundException_ShouldWorkProperly()
    {
        var ex = new NotFoundException("404", "Id", "Slot A-01 not found");
        ex.Message.Should().Contain("A-01");
        ex.ErrorCode.Should().Be("404");
        ex.ErrorField.Should().Be("Id");

        var err = new ErrorMessage { Message = "Parking error", ErrorCode = "400" };
        err.Message.Should().Be("Parking error");
        err.ErrorCode.Should().Be("400");
        err.ErrorDetails.Should().NotBeNull();

        var detail = new ErrorDetail { ErrorCode = ErrorCode.NotFound.ToString(), ErrorMessage = "Not found", ErrorField = "Id" };
        detail.ErrorCode.Should().Be(ErrorCode.NotFound.ToString());
        detail.ErrorMessage.Should().Be("Not found");
        detail.ErrorField.Should().Be("Id");
    }

    [Fact]
    public void ParkingSlotDto_Properties_ShouldBeSetCorrectly()
    {
        var dto = new ParkingSlotDto(
            Guid.NewGuid(),
            "A-01",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Z1",
            "Zone 1",
            1,
            SlotStatus.Available,
            SlotType.Standard,
            false,
            0f,
            0f,
            0f,
            0f,
            null,
            null,
            null,
            DateTime.UtcNow);

        dto.SlotCode.Should().Be("A-01");
        dto.SlotNumber.Should().Be(1);
        dto.Status.Should().Be(SlotStatus.Available);
        dto.SlotType.Should().Be(SlotType.Standard);
    }

    [Fact]
    public void ErrorExceptionHandler_ShouldMapExceptionsCorrectly()
    {
        var handler = new ErrorExceptionHandler();

        var (status1, msg1) = handler.HandleException(new NotFoundException("404", "Id", "Not found"));
        status1.Should().Be(404);
        msg1.ErrorDetails.Should().Contain(d => d.ErrorMessage == "Not found");

        var (status2, msg2) = handler.HandleException(new KeyNotFoundException("Key missing"));
        status2.Should().Be(404);

        var (status3, msg3) = handler.HandleException(new InvalidOperationException("Invalid operation"));
        status3.Should().Be(500);

        var (status4, msg4) = handler.HandleException(new Exception("Generic error"));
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
