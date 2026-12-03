using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Workforce.Application.Common.Exceptions;

/// <summary>
/// A service this request depends on (Parking or Identity) cannot be reached (HTTP 500, errorCode SERVICE_UNAVAILABLE).
/// </summary>
/// <param name="message">User-facing message.</param>
public class ServiceUnavailableException(string message) : Exception(message), IAppError
{
    /// <summary>Maps to HTTP 500.</summary>
    public ErrorKind Kind => ErrorKind.ServerError;

    /// <summary>SERVICE_UNAVAILABLE.</summary>
    public string ErrorCode => CommonErrorCodes.ServiceUnavailable;

    /// <summary>No single field is at fault.</summary>
    public string? ErrorField => null;
}
