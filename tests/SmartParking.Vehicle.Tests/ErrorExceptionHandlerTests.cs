using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;

namespace SmartParking.Vehicle.Tests;

public class ErrorExceptionHandlerTests
{
    private readonly ErrorExceptionHandler _handler = new();

    [Fact]
    public void HandleException_WithDuplicatePlateNumberException_ShouldReturn400()
    {
        var ex = new DuplicatePlateNumberException(new Exception("Inner error"));
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.Message.Should().Be(VehicleMessages.PlateRegisteredByAnotherAccount);
        body.ErrorCode.Should().Be(ErrorCodes.CODE_PLATE_IN_USE);
        body.Errors.Should().NotBeNull();
        body.Errors!.Should().ContainKey("licensePlate");
    }

    [Fact]
    public void HandleException_WithValidationException_ShouldReturn400AndGroupedErrors()
    {
        var failures = new List<ValidationFailure>
        {
            new("LicensePlate", "Invalid plate"),
            new("Brand", "Brand too long")
        };
        var ex = new ValidationException(failures);

        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Success.Should().BeFalse();
        body.ErrorCode.Should().Be(CommonErrorCodes.ValidationError);
        body.Errors.Should().NotBeNull();
        body.Errors!.Should().ContainKey("licensePlate");
        body.Errors!.Should().ContainKey("brand");
    }

    [Fact]
    public void HandleException_WithKeyNotFoundException_ShouldReturn404()
    {
        var ex = new KeyNotFoundException("Vehicle not found");
        var (status, body) = _handler.HandleException(ex);

        status.Should().Be(StatusCodes.Status404NotFound);
        body.Success.Should().BeFalse();
        body.Message.Should().Be("Vehicle not found");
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
        ErrorExceptionHandler.GetStatusCode(new DuplicatePlateNumberException(new Exception())).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new ValidationException("Validation")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new DbUpdateException("DB error")).Should().Be(StatusCodes.Status400BadRequest);
        ErrorExceptionHandler.GetStatusCode(new KeyNotFoundException("Not found")).Should().Be(StatusCodes.Status404NotFound);
        ErrorExceptionHandler.GetStatusCode(new InvalidOperationException("Unexpected")).Should().Be(StatusCodes.Status500InternalServerError);
    }

    private sealed class FieldAppError(string message, string errorCode, string? errorField) : Exception(message), IAppError
    {
        public ErrorKind Kind => ErrorKind.BadRequest;
        public string ErrorCode => errorCode;
        public string? ErrorField => errorField;
    }

    /// <summary>Covers empty ValidationException, ErrorField in HandleAppError, and ToCamelCase edge cases.</summary>
    [Fact]
    public void HandleException_CoversEmptyValidation_ErrorField_And_ToCamelCase()
    {
        var (valStatus, valBody) = _handler.HandleException(new ValidationException(Array.Empty<ValidationFailure>()));
        valStatus.Should().Be(StatusCodes.Status400BadRequest);
        valBody.Message.Should().Be(ErrorCodes.MSG_VALIDATION_FAILED);

        var (fieldStatus, fieldBody) = _handler.HandleException(new FieldAppError("Bad plate", "ERR", "LicensePlate"));
        fieldStatus.Should().Be(StatusCodes.Status400BadRequest);
        fieldBody.Errors.Should().ContainKey("licensePlate");

        ErrorExceptionHandler.ToCamelCase(null!).Should().BeNull();
        ErrorExceptionHandler.ToCamelCase(string.Empty).Should().BeEmpty();
        ErrorExceptionHandler.ToCamelCase("alreadyLower").Should().Be("alreadyLower");
        ErrorExceptionHandler.ToCamelCase("PascalCase").Should().Be("pascalCase");
    }
}
