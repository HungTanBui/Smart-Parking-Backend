using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.API.Middlewares;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class ErrorExceptionHandlerTests
{
    private readonly ErrorExceptionHandler _handler = new();

    [Fact]
    public void HandleException_WithNotFoundException_ShouldReturn404AndCorrectCode()
    {
        // Arrange
        var ex = new NotFoundException("Payment transaction not found");

        // Act
        var (status, body) = _handler.HandleException(ex);

        // Assert
        status.Should().Be(StatusCodes.Status404NotFound);
        body.Success.Should().BeFalse();
        body.Message.Should().Be("Payment transaction not found");
        body.ErrorCode.Should().Be(ErrorCodes.PaymentNotFound);
    }

    [Fact]
    public void HandleException_WithBadRequestException_ShouldReturn400()
    {
        // Arrange
        var ex = new BadRequestException("Invalid request parameter", ErrorCodes.BadRequest);

        // Act
        var (status, body) = _handler.HandleException(ex);

        // Assert
        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(ErrorCodes.BadRequest);
    }

    [Fact]
    public void HandleException_WithConflictException_ShouldReturn400()
    {
        // Arrange
        var ex = new ConflictException("Order already paid", ErrorCodes.PaymentAlreadyCompleted);

        // Act
        var (status, body) = _handler.HandleException(ex);

        // Assert
        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(ErrorCodes.PaymentAlreadyCompleted);
    }

    [Fact]
    public void HandleException_WithValidationException_ShouldReturn400AndGroupedErrors()
    {
        // Arrange
        var failures = new List<ValidationFailure>
        {
            new("Amount", "Amount must be greater than zero"),
            new("OrderInfo", "OrderInfo is required")
        };
        var ex = new ValidationException(failures);

        // Act
        var (status, body) = _handler.HandleException(ex);

        // Assert
        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.ValidationError);
        body.Errors.Should().NotBeNull();
        body.Errors!.Should().ContainKey("amount");
        body.Errors!.Should().ContainKey("orderInfo");
    }

    [Fact]
    public void HandleException_WithDbUpdateException_ShouldReturn400()
    {
        // Arrange
        var ex = new DbUpdateException("DB update failed");

        // Act
        var (status, body) = _handler.HandleException(ex);

        // Assert
        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.BadRequest);
    }

    [Fact]
    public void HandleException_WithUnhandledException_ShouldReturn500()
    {
        // Arrange
        var ex = new InvalidOperationException("Something unexpected crashed");

        // Act
        var (status, body) = _handler.HandleException(ex);

        // Assert
        status.Should().Be(StatusCodes.Status500InternalServerError);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.UnexpectedError);
        body.Message.Should().Be(PaymentMessages.InternalServerError);
    }

    [Fact]
    public void GetStatusCode_ShouldReturnExpectedStatusCodeForTypes()
    {
        ErrorExceptionHandler.GetStatusCode(new NotFoundException("Not found")).Should().Be(StatusCodes.Status404NotFound);
        ErrorExceptionHandler.GetStatusCode(new BadRequestException("Bad request")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new ConflictException("Conflict")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new ValidationException("Validation")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new DbUpdateException("DB error")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new KeyNotFoundException("Not found")).Should().Be(StatusCodes.Status404NotFound);
        ErrorExceptionHandler.GetStatusCode(new InvalidOperationException("Unexpected")).Should().Be(StatusCodes.Status500InternalServerError);
    }
}

