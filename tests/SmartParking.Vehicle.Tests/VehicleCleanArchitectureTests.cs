using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Vehicle.API.Controllers.Base;
using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application;
using SmartParking.Vehicle.Application.Common.Enums;
using SmartParking.Vehicle.Application.Common.Models.Exceptions;
using SmartParking.Vehicle.Domain.Entities;
using System.IO;

namespace SmartParking.Vehicle.Tests;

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
    public void Resources_Properties_ReturnExpectedValues()
    {
        Resources.CommonErrorMessage.Should().NotBeNullOrEmpty();
        Resources.DbUpdateExceptionMessage.Should().NotBeNullOrEmpty();
        Resources.NotImplementedExceptionMessage.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void ErrorMessage_And_NotFoundException_ShouldWorkProperly()
    {
        var ex = new NotFoundException("404", "Id", "Vehicle veh-123 not found");
        ex.Message.Should().Contain("veh-123");
        ex.ErrorCode.Should().Be("404");
        ex.ErrorField.Should().Be("Id");

        var err = new ErrorMessage { Message = "Vehicle error", ErrorCode = "400" };
        err.Message.Should().Be("Vehicle error");
        err.ErrorCode.Should().Be("400");
        err.ErrorDetails.Should().NotBeNull();

        var detail = new ErrorDetail { ErrorCode = ErrorCode.NotFound.ToString(), ErrorMessage = "Not found", ErrorField = "Id" };
        detail.ErrorCode.Should().Be(ErrorCode.NotFound.ToString());
        detail.ErrorMessage.Should().Be("Not found");
        detail.ErrorField.Should().Be("Id");
    }

    [Fact]
    public void VehicleRegistrationCertificate_Properties_ShouldBeSetCorrectly()
    {
        var userId = Guid.NewGuid();
        var cert = VehicleRegistrationCertificate.Create(
            userId: userId,
            licensePlate: "51K-123.45",
            vehicleBrand: "VinFast",
            vehicleModel: "VF 8",
            vehicleColor: "Đen",
            engineNumber: "ENG123",
            chassisNumber: "CHA456",
            imageUrl: "https://example.com/cert.jpg",
            rawOcrData: "RAW OCR"
        );

        cert.UserId.Should().Be(userId);
        cert.LicensePlate.Should().Be("51K-123.45");
        cert.VehicleBrand.Should().Be("VinFast");
        cert.VehicleModel.Should().Be("VF 8");
        cert.VehicleColor.Should().Be("Đen");
        cert.ImageUrl.Should().Be("https://example.com/cert.jpg");

        var vehId = Guid.NewGuid();
        cert.LinkToVehicle(vehId);
        cert.VehicleId.Should().Be(vehId);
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
