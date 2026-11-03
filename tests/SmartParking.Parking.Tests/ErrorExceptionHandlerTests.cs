using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.API.Middlewares;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Shared.Contracts.Errors;
using Xunit;

namespace SmartParking.Parking.Tests;

public class ErrorExceptionHandlerTests
{
    private readonly ErrorExceptionHandler _handler = new();

    [Fact]
    public void HandleException_WithConflictException_ShouldReturn400()
    {
        var ex = new ConflictException("Code already exists");
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.Message.Should().Be("Code already exists");
        body.ErrorCode.Should().Be(CommonErrorCodes.Conflict);
    }

    [Fact]
    public void HandleException_WithUniqueConstraintViolationException_ShouldReturn400()
    {
        var ex = new UniqueConstraintViolationException(new Exception("Unique constraint error"));
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.Message.Should().Be(ParkingLotMessages.CodeExists);
        body.ErrorCode.Should().Be(CommonErrorCodes.Conflict);
    }

    [Fact]
    public void HandleException_WithValidationException_ShouldReturn400AndGroupedErrors()
    {
        var failures = new List<ValidationFailure>
        {
            new("LotName", "LotName is required"),
            new("LotCode", "LotCode is invalid")
        };
        var ex = new ValidationException(failures);

        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.ValidationError);
        body.Errors.Should().NotBeNull();
        body.Errors!.Should().ContainKey("lotName");
        body.Errors!.Should().ContainKey("lotCode");
    }

    [Fact]
    public void HandleException_WithKeyNotFoundException_ShouldReturn404()
    {
        var ex = new KeyNotFoundException("Lot not found");
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status404NotFound);
        body.Success.Should().BeFalse();
        body.Message.Should().Be("Lot not found");
        body.ErrorCode.Should().Be(CommonErrorCodes.NotFound);
    }

    [Fact]
    public void HandleException_WithDbUpdateException_ShouldReturn400()
    {
        var ex = new DbUpdateException("DB update failed");
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.BadRequest);
    }

    [Fact]
    public void GetStatusCode_ShouldReturnExpectedStatusCodeForTypes()
    {
        ErrorExceptionHandler.GetStatusCode(new ConflictException("Conflict")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new UniqueConstraintViolationException(new Exception())).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new ValidationException("Validation")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new DbUpdateException("DB error")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new KeyNotFoundException("Not found")).Should().Be(StatusCodes.Status404NotFound);
        ErrorExceptionHandler.GetStatusCode(new InvalidOperationException("Unexpected")).Should().Be(StatusCodes.Status500InternalServerError);
    }
}

