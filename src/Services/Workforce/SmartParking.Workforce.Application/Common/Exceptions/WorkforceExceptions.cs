using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Workforce.Application.Common.Exceptions;

/// <summary>The request conflicts with existing data (HTTP 400, errorCode CONFLICT unless a specific code is given).</summary>
/// <param name="message">User-facing message.</param>
/// <param name="errorCode">Error code; CONFLICT by default.</param>
public class ConflictException(string message, string errorCode = CommonErrorCodes.Conflict) : Exception(message), IAppError
{
    /// <summary>Maps to HTTP 400 (the team reports conflicts as 400).</summary>
    public ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>The error code returned to the client.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>No single field is at fault.</summary>
    public string? ErrorField => null;
}

/// <summary>A business rule rejects the request (HTTP 400, errorCode BAD_REQUEST unless a specific code is given).</summary>
/// <param name="message">User-facing message.</param>
/// <param name="errorCode">Error code; BAD_REQUEST by default.</param>
public class BusinessRuleException(string message, string errorCode = CommonErrorCodes.BadRequest) : Exception(message), IAppError
{
    /// <summary>Maps to HTTP 400.</summary>
    public ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>The error code returned to the client.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>No single field is at fault.</summary>
    public string? ErrorField => null;
}

/// <summary>The caller is signed in but may not act on this resource (HTTP 403).</summary>
/// <param name="message">User-facing message.</param>
/// <param name="errorCode">Error code; FORBIDDEN by default.</param>
public class ForbiddenException(string message, string errorCode = CommonErrorCodes.Forbidden) : Exception(message), IAppError
{
    /// <summary>Maps to HTTP 403.</summary>
    public ErrorKind Kind => ErrorKind.Forbidden;

    /// <summary>The error code returned to the client.</summary>
    public string ErrorCode { get; } = errorCode;

    /// <summary>No single field is at fault.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// Raised by the persistence layer when a unique index is violated (e.g. two managers adding the same position at
/// once). The error handler answers 400 CONFLICT.
/// </summary>
/// <param name="innerException">The database error.</param>
public class UniqueConstraintViolationException(Exception innerException)
    : Exception("A unique constraint was violated.", innerException);

/// <summary>
/// Raised when a save finds that another request changed or removed the same row first (EF Core
/// DbUpdateConcurrencyException). Answered as 400 CONFLICT so the client reloads and retries.
/// </summary>
/// <param name="innerException">The EF Core concurrency error.</param>
public class ConcurrencyException(Exception innerException)
    : Exception("Dữ liệu vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.", innerException), IAppError
{
    /// <summary>Maps to HTTP 400 (the team reports conflicts as 400).</summary>
    public ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>CONFLICT.</summary>
    public string ErrorCode => CommonErrorCodes.Conflict;

    /// <summary>No single field is at fault.</summary>
    public string? ErrorField => null;
}
