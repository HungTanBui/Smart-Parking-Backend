using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.Application.Common.Exceptions;

/// <summary>A service this request depends on (for example Identity) cannot be reached (HTTP 500, errorCode SERVICE_UNAVAILABLE).</summary>
public class ServiceUnavailableException(string message) : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.ServerError;
    public string ErrorCode => CommonErrorCodes.ServiceUnavailable;
    public string? ErrorField => null;
}
