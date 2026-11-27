using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.Application.Common.Exceptions;

/// <summary>The request conflicts with existing data (HTTP 400, errorCode CONFLICT unless a specific code is given).</summary>
public class ConflictException(string message, string errorCode = ErrorCodes.CODE_CONFLICT) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.BadRequest;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>A business rule rejects the request (HTTP 400, errorCode BAD_REQUEST unless a specific code is given).</summary>
public class BusinessRuleException(string message, string errorCode = ErrorCodes.CODE_BAD_REQUEST) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.BadRequest;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>The caller is not signed in or cannot be identified (HTTP 401).</summary>
public class UnauthorizedException(string message, string errorCode = ErrorCodes.CODE_UNAUTHORIZED) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Unauthorized;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>The caller is signed in but may not act on this resource (HTTP 403).</summary>
public class ForbiddenException(string message, string errorCode = ErrorCodes.CODE_FORBIDDEN) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Forbidden;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>
/// Raised by the persistence layer when a unique index is violated (e.g. two admins creating the same code at once).
/// Handlers translate it into a <see cref="ConflictException"/> with a user-facing message.
/// </summary>
public class UniqueConstraintViolationException : Exception
{
    /// <summary>Initializes a new instance of <see cref="UniqueConstraintViolationException"/>.</summary>
    /// <param name="innerException">The underlying database exception.</param>
    public UniqueConstraintViolationException(Exception innerException)
        : base("A unique constraint was violated.", innerException) { }
}

/// <summary>
/// Thrown when an optimistic concurrency token conflict occurs during save (e.g. DbUpdateConcurrencyException).
/// </summary>
public class ConcurrencyException : ConflictException
{
    /// <summary>Initializes a new instance of <see cref="ConcurrencyException"/>.</summary>
    /// <param name="message">The localized concurrency conflict message.</param>
    public ConcurrencyException(string message = "Dữ liệu vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.")
        : base(message, ErrorCodes.CODE_SLOT_ALREADY_RESERVED)
    {
    }
}
