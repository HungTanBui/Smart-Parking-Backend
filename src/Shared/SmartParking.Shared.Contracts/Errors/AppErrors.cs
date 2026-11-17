namespace SmartParking.Shared.Contracts.Errors;

/// <summary>
/// Kind of a failure. It alone decides the HTTP status: 400, 401, 403, 404, 409 and 500;
/// the errorCode tells cases apart. 409 is used for conflicts with the current state (Owner decision 17/11).
/// </summary>
public enum ErrorKind
{
    /// <summary>Invalid request or broken business rule, including rate limits (400).</summary>
    BadRequest,

    /// <summary>Not signed in, or the token or credentials are invalid (401).</summary>
    Unauthorized,

    /// <summary>Signed in but not allowed (403).</summary>
    Forbidden,

    /// <summary>The resource does not exist (404).</summary>
    NotFound,

    /// <summary>Server fault, including a dependency that cannot be reached (500).</summary>
    ServerError,

    /// <summary>The request conflicts with the current state: already paid, slot taken, duplicate (409).</summary>
    Conflict
}

/// <summary>
/// An exception that carries its own error code and kind. Every service's typed exceptions implement it,
/// so error middleware picks the status from the type and never from the message text.
/// </summary>
public interface IAppError
{
    /// <summary>Gets the kind of failure, which sets the HTTP status.</summary>
    ErrorKind Kind { get; }

    /// <summary>Gets the machine-readable UPPER_SNAKE_CASE error code.</summary>
    string ErrorCode { get; }

    /// <summary>Gets the request field that caused the error, when there is one.</summary>
    string? ErrorField { get; }
}

/// <summary>
/// Maps an <see cref="ErrorKind"/> to its HTTP status code.
/// </summary>
public static class ErrorKinds
{
    /// <summary>
    /// Gets the HTTP status code for a kind of failure.
    /// </summary>
    /// <param name="kind">The kind of failure.</param>
    /// <returns>400, 401, 403, 404, 409 or 500.</returns>
    public static int ToStatusCode(ErrorKind kind) => kind switch
    {
        ErrorKind.BadRequest => 400,
        ErrorKind.Unauthorized => 401,
        ErrorKind.Forbidden => 403,
        ErrorKind.NotFound => 404,
        ErrorKind.Conflict => 409,
        _ => 500
    };
}

/// <summary>
/// Error codes shared by every service. Service-specific codes live next to each service's messages.
/// </summary>
public static class CommonErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string BadRequest = "BAD_REQUEST";
    public const string Conflict = "CONFLICT";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string RateLimited = "RATE_LIMITED";
    public const string ServiceUnavailable = "SERVICE_UNAVAILABLE";
    public const string UnexpectedError = "UNEXPECTED_ERROR";
}
