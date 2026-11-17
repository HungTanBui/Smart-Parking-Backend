using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.Application.Common.Exceptions;

/// <summary>The requested resource does not exist (HTTP 404, errorCode NOT_FOUND unless a specific code is given).</summary>
public class NotFoundException : Exception, IAppError
{
    public string ErrorCode { get; set; }
    public string? ErrorField { get; set; }
    public string? ErrorMessage { get; set; }
    public ErrorKind Kind => ErrorKind.NotFound;

    public NotFoundException(string message) : base(message)
    {
        ErrorCode = CommonErrorCodes.NotFound;
        ErrorMessage = message;
    }

    public NotFoundException(string? errorCode, string? errorField, string? errorMessage) : base(errorMessage)
    {
        ErrorCode = errorCode ?? CommonErrorCodes.NotFound;
        ErrorField = errorField;
        ErrorMessage = errorMessage;
    }
}

/// <summary>The request conflicts with the current state (HTTP 400, errorCode CONFLICT unless a specific code is given).</summary>
public class ConflictException(string message, string errorCode = CommonErrorCodes.Conflict) : Exception(message), IAppError
{
    public virtual ErrorKind Kind => ErrorKind.BadRequest;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>A parking place already belongs to an active session (HTTP 409).</summary>
public sealed class SlotOccupiedException() : ConflictException(
    "Ô đỗ đã có xe đang gửi. Vui lòng chọn ô đỗ khác.", "SLOT_OCCUPIED")
{
    public override ErrorKind Kind => ErrorKind.Conflict;
}

/// <summary>The request is invalid (HTTP 400, errorCode BAD_REQUEST unless a specific code is given).</summary>
public class BadRequestException(string message, string errorCode = CommonErrorCodes.BadRequest) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.BadRequest;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>The caller is not signed in (HTTP 401).</summary>
public class UnauthorizedException(string message, string errorCode = CommonErrorCodes.Unauthorized) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Unauthorized;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>The caller is signed in but not allowed (HTTP 403).</summary>
public class ForbiddenException(string message, string errorCode = CommonErrorCodes.Forbidden) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Forbidden;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}
