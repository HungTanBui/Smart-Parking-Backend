using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Identity.Application.Common.Exceptions;

/// <summary>
/// Base class for all typed Identity domain and application exceptions.
/// Inherits from InvalidOperationException for backwards compatibility with existing assertions.
/// </summary>
public abstract class IdentityException : InvalidOperationException, IAppError
{
    /// <summary>
    /// Gets the UPPER_SNAKE_CASE machine-readable error code.
    /// </summary>
    /// <summary>
    /// Gets the kind of failure, which sets the HTTP status.
    /// </summary>
    public abstract ErrorKind Kind { get; }

    public string ErrorCode { get; }

    /// <summary>
    /// Gets the optional field or property name associated with this exception.
    /// </summary>
    public string? ErrorField { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityException"/> class.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    /// <param name="innerException">Optional inner exception reference.</param>
    protected IdentityException(string errorCode, string message, string? errorField = null, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        ErrorField = errorField;
    }
}

/// <summary>
/// Resource not found -> maps to HTTP 404.
/// Inherits from Models.Exceptions.NotFoundException for full backward compatibility.
/// </summary>
public class NotFoundException : SmartParking.Identity.Application.Common.Models.Exceptions.NotFoundException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotFoundException"/> class with an error code and message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    public NotFoundException(string errorCode, string message, string? errorField = null)
        : base(errorCode, errorField, message)
    {
    }
}

/// <summary>
/// Business conflict (e.g. email already exists, duplicate state) -> maps to HTTP 409.
/// </summary>
public class ConflictException : IdentityException
{
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConflictException"/> class with an error code and message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    public ConflictException(string errorCode, string message, string? errorField = null)
        : base(errorCode, message, errorField)
    {
    }
}

/// <summary>
/// Authentication failure or missing/invalid token -> maps to HTTP 401.
/// </summary>
public class UnauthorizedException : IdentityException
{
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.Unauthorized;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnauthorizedException"/> class with an error code and message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    public UnauthorizedException(string errorCode, string message, string? errorField = null)
        : base(errorCode, message, errorField)
    {
    }
}

/// <summary>
/// Access forbidden or self-action restriction -> maps to HTTP 403.
/// </summary>
public class ForbiddenException : IdentityException
{
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.Forbidden;

    /// <summary>
    /// Initializes a new instance of the <see cref="ForbiddenException"/> class with an error code and message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    public ForbiddenException(string errorCode, string message, string? errorField = null)
        : base(errorCode, message, errorField)
    {
    }
}

/// <summary>
/// Business rule violation -> maps to HTTP 400.
/// </summary>
public class BusinessRuleException : IdentityException
{
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>
    /// Initializes a new instance of the <see cref="BusinessRuleException"/> class with an error code and message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    public BusinessRuleException(string errorCode, string message, string? errorField = null)
        : base(errorCode, message, errorField)
    {
    }
}

/// <summary>
/// Rate limiting or lockout triggered -> maps to HTTP 429.
/// </summary>
public class TooManyRequestsException : IdentityException
{
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.BadRequest;

    /// <summary>
    /// Initializes a new instance of the <see cref="TooManyRequestsException"/> class with an error code and message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    public TooManyRequestsException(string errorCode, string message, string? errorField = null)
        : base(errorCode, message, errorField)
    {
    }
}

/// <summary>
/// Upstream dependency unavailable (e.g. storage, Google auth, external service) -> maps to HTTP 503.
/// </summary>
public class ServiceUnavailableException : IdentityException
{
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.ServerError;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceUnavailableException"/> class with an error code, message, field, and inner exception.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="message">The human-readable error description.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    /// <param name="innerException">Optional inner exception.</param>
    public ServiceUnavailableException(string errorCode, string message, string? errorField = null, Exception? innerException = null)
        : base(errorCode, message, errorField, innerException)
    {
    }
}
