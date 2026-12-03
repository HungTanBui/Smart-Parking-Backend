using SmartParking.Session.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.Application.Common.Exceptions;

/// <summary>The requested resource does not exist (HTTP 404, errorCode NOT_FOUND unless a specific code is given).</summary>
public class NotFoundException : Exception, IAppError
{
    /// <summary>Gets or sets the machine-readable error code.</summary>
    public string ErrorCode { get; set; }

    /// <summary>Gets or sets the optional field associated with the error.</summary>
    public string? ErrorField { get; set; }

    /// <summary>Gets or sets the user-facing error message.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Gets the error kind mapping to HTTP 404.</summary>
    public ErrorKind Kind => ErrorKind.NotFound;

    /// <summary>
    /// Initializes a new instance of <see cref="NotFoundException"/> with the default not-found error code.
    /// </summary>
    /// <param name="message">Error message.</param>
    public NotFoundException(string message) : base(message)
    {
        ErrorCode = ErrorCodes.CODE_NOT_FOUND;
        ErrorMessage = message;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="NotFoundException"/> with an explicit error code, field, and message.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code.</param>
    /// <param name="errorField">Optional error field name.</param>
    /// <param name="errorMessage">User-facing error message.</param>
    public NotFoundException(string? errorCode, string? errorField, string? errorMessage) : base(errorMessage)
    {
        ErrorCode = errorCode ?? ErrorCodes.CODE_NOT_FOUND;
        ErrorField = errorField;
        ErrorMessage = errorMessage;
    }
}

/// <summary>The request conflicts with the current state (HTTP 400, errorCode CONFLICT unless a specific code is given).</summary>
public class ConflictException(string message, string errorCode = ErrorCodes.CODE_CONFLICT) : Exception(message), IAppError
{
    /// <summary>Gets the error kind mapping to HTTP status.</summary>
    public virtual ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>Gets the machine-readable error code.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>Gets the optional field associated with the error.</summary>
    public string? ErrorField => null;
}

/// <summary>A parking place already belongs to an active session (HTTP 409).</summary>
public sealed class SlotOccupiedException() : ConflictException(
    "Ô đỗ đã có xe đang gửi. Vui lòng chọn ô đỗ khác.", "SLOT_OCCUPIED")
{
    /// <summary>Gets the error kind mapping to HTTP 409.</summary>
    public override ErrorKind Kind => ErrorKind.Conflict;
}

/// <summary>The request is invalid (HTTP 400, errorCode BAD_REQUEST unless a specific code is given).</summary>
public class BadRequestException(string message, string errorCode = ErrorCodes.CODE_BAD_REQUEST) : Exception(message), IAppError
{
    /// <summary>Gets the error kind mapping to HTTP 400.</summary>
    public ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>Gets the machine-readable error code.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>Gets the optional field associated with the error.</summary>
    public string? ErrorField => null;
}

/// <summary>The caller is not signed in (HTTP 401).</summary>
public class UnauthorizedException(string message, string errorCode = ErrorCodes.CODE_UNAUTHORIZED) : Exception(message), IAppError
{
    /// <summary>Gets the error kind mapping to HTTP 401.</summary>
    public ErrorKind Kind => ErrorKind.Unauthorized;

    /// <summary>Gets the machine-readable error code.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>Gets the optional field associated with the error.</summary>
    public string? ErrorField => null;
}

/// <summary>The caller is signed in but not allowed (HTTP 403).</summary>
public class ForbiddenException(string message, string errorCode = ErrorCodes.CODE_FORBIDDEN) : Exception(message), IAppError
{
    /// <summary>Gets the error kind mapping to HTTP 403.</summary>
    public ErrorKind Kind => ErrorKind.Forbidden;

    /// <summary>Gets the machine-readable error code.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>Gets the optional field associated with the error.</summary>
    public string? ErrorField => null;
}
