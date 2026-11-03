using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Shared.Contracts.Errors;
using Xunit;

namespace SmartParking.Session.Tests;

public class ErrorExceptionHandlerTests
{
    private readonly ErrorExceptionHandler _handler = new();

    [Fact]
    public void HandleException_WithValidationException_ShouldReturn400AndGroupedErrors()
    {
        var failures = new List<ValidationFailure>
        {
            new("PlateNumber", "Invalid plate number"),
            new("SlotId", "SlotId required")
        };
        var ex = new ValidationException(failures);

        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.ValidationError);
        body.Errors.Should().NotBeNull();
        body.Errors!.Should().ContainKey("plateNumber");
        body.Errors!.Should().ContainKey("slotId");
    }

    [Fact]
    public void HandleException_WithKeyNotFoundException_ShouldReturn404()
    {
        var ex = new KeyNotFoundException("Session not found");
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status404NotFound);
        body.Success.Should().BeFalse();
        body.Message.Should().Be("Session not found");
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
        ErrorExceptionHandler.GetStatusCode(new ValidationException("Validation")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new DbUpdateException("DB error")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new KeyNotFoundException("Not found")).Should().Be(StatusCodes.Status404NotFound);
        ErrorExceptionHandler.GetStatusCode(new InvalidOperationException("Unexpected")).Should().Be(StatusCodes.Status500InternalServerError);
    }
}

