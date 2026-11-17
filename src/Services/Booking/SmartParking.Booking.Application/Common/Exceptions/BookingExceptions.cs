using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Booking.Application.Common.Exceptions;

/// <summary>
/// Thrown when the requested resource is not found (HTTP 404).
/// </summary>
public class NotFoundException : Exception, IAppError
{
    /// <summary>
    /// Initializes a new instance of <see cref="NotFoundException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Error code.</param>
    public NotFoundException(string message, string errorCode = CommonErrorCodes.NotFound) : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Error kind mapping to HTTP status.</summary>
    public ErrorKind Kind => ErrorKind.NotFound;

    /// <summary>Machine-readable error code.</summary>
    public string ErrorCode { get; }

    /// <summary>Field associated with error if any.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// The request conflicts with existing data or state (HTTP 400 or 409).
/// </summary>
public class ConflictException : Exception, IAppError
{
    /// <summary>
    /// Initializes a new instance of <see cref="ConflictException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Error code.</param>
    public ConflictException(string message, string errorCode = CommonErrorCodes.Conflict) : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Initializes a conflict that tells the client what it conflicts with (returned as the response's <c>data</c>).
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Error code.</param>
    /// <param name="data">Details of the existing item, e.g. the booking the user must cancel first.</param>
    public ConflictException(string message, string errorCode, object? data) : base(message)
    {
        ErrorCode = errorCode;
        Details = data;
    }

    /// <summary>What the request conflicts with, or null.</summary>
    public object? Details { get; }

    /// <summary>Error kind mapping to HTTP status.</summary>
    public ErrorKind Kind => ErrorKind.Conflict;

    /// <summary>Machine-readable error code.</summary>
    public string ErrorCode { get; }

    /// <summary>Field associated with error if any.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// A business rule rejects the request (HTTP 400).
/// </summary>
public class BusinessRuleException : Exception, IAppError
{
    /// <summary>
    /// Initializes a new instance of <see cref="BusinessRuleException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Error code.</param>
    public BusinessRuleException(string message, string errorCode = CommonErrorCodes.BadRequest) : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Error kind mapping to HTTP status.</summary>
    public ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>Machine-readable error code.</summary>
    public string ErrorCode { get; }

    /// <summary>Field associated with error if any.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// The caller is not signed in or cannot be identified (HTTP 401).
/// </summary>
public class UnauthorizedException : Exception, IAppError
{
    /// <summary>
    /// Initializes a new instance of <see cref="UnauthorizedException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Error code.</param>
    public UnauthorizedException(string message, string errorCode = CommonErrorCodes.Unauthorized) : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Error kind mapping to HTTP status.</summary>
    public ErrorKind Kind => ErrorKind.Unauthorized;

    /// <summary>Machine-readable error code.</summary>
    public string ErrorCode { get; }

    /// <summary>Field associated with error if any.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when the caller is signed in but may not act on this lot or reservation (403).
/// </summary>
public class ForbiddenException : Exception, IAppError
{
    /// <summary>
    /// Initializes a new instance of <see cref="ForbiddenException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Error code.</param>
    public ForbiddenException(string message, string errorCode = CommonErrorCodes.Forbidden) : base(message)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Error kind mapping to HTTP status.</summary>
    public ErrorKind Kind => ErrorKind.Forbidden;

    /// <summary>Machine-readable error code.</summary>
    public string ErrorCode { get; }

    /// <summary>Field associated with error if any.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when an external dependent service (e.g., Payment or Parking gRPC) cannot be reached.
/// </summary>
public class ServiceUnavailableException : Exception, IAppError
{
    /// <summary>
    /// Initializes a new instance of <see cref="ServiceUnavailableException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    public ServiceUnavailableException(string message) : base(message) { }

    /// <summary>Error kind mapping to HTTP status.</summary>
    public ErrorKind Kind => ErrorKind.ServerError;

    /// <summary>Machine-readable error code.</summary>
    public string ErrorCode => CommonErrorCodes.UnexpectedError;

    /// <summary>Field associated with error if any.</summary>
    public string? ErrorField => null;
}

/// <summary>
/// Raised by the persistence layer when a unique index or constraint is violated.
/// </summary>
public class UniqueConstraintViolationException : Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="UniqueConstraintViolationException"/>.
    /// </summary>
    /// <param name="innerException">Underlying database exception.</param>
    public UniqueConstraintViolationException(Exception innerException)
        : base("A unique constraint was violated.", innerException) { }
}

/// <summary>
/// Thrown when an optimistic concurrency token conflict occurs during save.
/// </summary>
public class ConcurrencyException : ConflictException
{
    /// <summary>
    /// Initializes a new instance of <see cref="ConcurrencyException"/>.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="innerException">Underlying database exception.</param>
    public ConcurrencyException(string message = "Dữ liệu vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.", Exception? innerException = null)
        : base(message, "SLOT_ALREADY_RESERVED")
    {
    }
}
