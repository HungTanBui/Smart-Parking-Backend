using FluentAssertions;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class PaymentExceptionsTests
{
    [Fact]
    public void NotFoundException_ShouldSetCorrectKindAndProperties()
    {
        var ex = new NotFoundException("Not found message");
        ex.Kind.Should().Be(ErrorKind.NotFound);
        ex.ErrorCode.Should().Be(ErrorCodes.PaymentNotFound);
        ex.ErrorMessage.Should().Be("Not found message");

        var exCustom = new NotFoundException("CUSTOM_CODE", "fieldName", "Custom error");
        exCustom.Kind.Should().Be(ErrorKind.NotFound);
        exCustom.ErrorCode.Should().Be("CUSTOM_CODE");
        exCustom.ErrorField.Should().Be("fieldName");
        exCustom.ErrorMessage.Should().Be("Custom error");
    }

    [Fact]
    public void BadRequestException_ShouldSetBadRequestKind()
    {
        var ex = new BadRequestException("Bad request", ErrorCodes.PaymentAmountInvalid);
        ex.Kind.Should().Be(ErrorKind.BadRequest);
        ex.ErrorCode.Should().Be(ErrorCodes.PaymentAmountInvalid);
        ex.ErrorField.Should().BeNull();
    }

    [Fact]
    public void ConflictException_ShouldSetBadRequestKindAndErrorCode()
    {
        var ex = new ConflictException("Conflict occurred", ErrorCodes.PaymentAlreadyCompleted);
        ex.Kind.Should().Be(ErrorKind.BadRequest);
        ex.ErrorCode.Should().Be(ErrorCodes.PaymentAlreadyCompleted);
    }

    [Fact]
    public void UnauthorizedException_ShouldSetUnauthorizedKind()
    {
        var ex = new UnauthorizedException("Unauthorized");
        ex.Kind.Should().Be(ErrorKind.Unauthorized);
        ex.ErrorCode.Should().Be(ErrorCodes.Unauthorized);
    }

    [Fact]
    public void ForbiddenException_ShouldSetForbiddenKind()
    {
        var ex = new ForbiddenException("Forbidden");
        ex.Kind.Should().Be(ErrorKind.Forbidden);
        ex.ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public void PaymentGatewayException_ShouldSetProperties()
    {
        var ex = new PaymentGatewayException("Gateway timeout", ErrorCodes.VnpayGatewayError);
        ex.Kind.Should().Be(ErrorKind.BadRequest);
        ex.ErrorCode.Should().Be(ErrorCodes.VnpayGatewayError);
    }
}

