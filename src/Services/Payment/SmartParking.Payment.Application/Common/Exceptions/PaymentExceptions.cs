using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Payment.Application.Common.Exceptions;

/// <summary>
/// Thrown when a requested payment transaction does not exist (HTTP 404).
/// </summary>
public class NotFoundException : Exception, IAppError
{
    public string ErrorCode { get; set; }
    public string? ErrorField { get; set; }
    public string? ErrorMessage { get; set; }
    public ErrorKind Kind => ErrorKind.NotFound;

    public NotFoundException(string message) : base(message)
    {
        ErrorCode = ErrorCodes.PaymentNotFound;
        ErrorMessage = message;
    }

    public NotFoundException(string message, string errorCode) : base(message)
    {
        ErrorCode = errorCode;
        ErrorMessage = message;
    }

    public NotFoundException(string? errorCode, string? errorField, string? errorMessage) : base(errorMessage)
    {
        ErrorCode = errorCode ?? ErrorCodes.PaymentNotFound;
        ErrorField = errorField;
        ErrorMessage = errorMessage;
    }
}

/// <summary>
/// Thrown when a payment request conflicts with the current transaction state (HTTP 400).
/// </summary>
public class ConflictException(string message, string errorCode = ErrorCodes.Conflict) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.BadRequest;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when a payment request parameters are invalid or violate domain rules (HTTP 400).
/// </summary>
public class BadRequestException(string message, string errorCode = ErrorCodes.BadRequest) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.BadRequest;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when the user is unauthenticated or token is expired (HTTP 401).
/// </summary>
public class UnauthorizedException(string message = PaymentMessages.UnauthorizedAccess, string errorCode = ErrorCodes.Unauthorized) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Unauthorized;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when the authenticated user lacks permission for the payment resource (HTTP 403).
/// </summary>
public class ForbiddenException(string message = PaymentMessages.ForbiddenAccess, string errorCode = ErrorCodes.Forbidden) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Forbidden;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when a payment gateway communication or checksum failure occurs (HTTP 500 / 400).
/// </summary>
public class PaymentGatewayException(string message, string errorCode = ErrorCodes.VnpayGatewayError, ErrorKind kind = ErrorKind.BadRequest) : Exception(message), IAppError
{
    public ErrorKind Kind { get; } = kind;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

