using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Vehicle.Application.Common.Exceptions;

/// <summary>
/// Base of the typed Vehicle exceptions: each carries its errorCode and kind, which sets the HTTP status.
/// </summary>
public abstract class VehicleException : Exception, IAppError
{
    protected VehicleException(string message, string errorCode) : base(message)
    {
        ErrorCode = errorCode;
    }

    public abstract ErrorKind Kind { get; }
    public string ErrorCode { get; }
    public virtual string? ErrorField => null;
}

/// <summary>The vehicle or image does not exist (HTTP 404).</summary>
public sealed class NotFoundException(string message, string errorCode = CommonErrorCodes.NotFound) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.NotFound;
}

/// <summary>The request conflicts with existing data (HTTP 400).</summary>
public sealed class ConflictException(string message, string errorCode = CommonErrorCodes.Conflict) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.BadRequest;
}

/// <summary>A business rule rejects the request (HTTP 400).</summary>
public sealed class BusinessRuleException(string message, string errorCode = CommonErrorCodes.BadRequest) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.BadRequest;
}

/// <summary>The input cannot be processed, for example an unreadable registration certificate (HTTP 400).</summary>
public sealed class UnprocessableException(string message, string errorCode = CommonErrorCodes.BadRequest) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.BadRequest;
}

/// <summary>The caller is not signed in (HTTP 401).</summary>
public sealed class UnauthorizedException(string message, string errorCode = CommonErrorCodes.Unauthorized) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.Unauthorized;
}

/// <summary>The caller is authenticated but forbidden from performing this action (HTTP 403).</summary>
public sealed class ForbiddenException(string message, string errorCode = CommonErrorCodes.Forbidden) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.Forbidden;
}

/// <summary>A dependency such as image storage or OCR cannot be reached (HTTP 500).</summary>
public sealed class ServiceUnavailableException(string message, string errorCode = CommonErrorCodes.ServiceUnavailable) : VehicleException(message, errorCode)
{
    public override ErrorKind Kind => ErrorKind.ServerError;
}

/// <summary>
/// Raised by the persistence layer when an active plate is already registered; handlers translate it.
/// </summary>
public sealed class DuplicatePlateNumberException : Exception
{
    public DuplicatePlateNumberException(Exception innerException)
        : base("Duplicate active plate number.", innerException) { }
}

/// <summary>The registration OCR dependency is unavailable (HTTP 500).</summary>
public sealed class OcrServiceUnavailableException() : VehicleException(
    VehicleMessages.OcrServiceUnavailable, "OCR_SERVICE_UNAVAILABLE")
{
    public override ErrorKind Kind => ErrorKind.ServerError;
}
