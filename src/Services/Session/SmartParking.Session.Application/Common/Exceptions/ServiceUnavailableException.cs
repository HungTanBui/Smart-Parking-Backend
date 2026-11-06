using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.Application.Common.Exceptions;

/// <summary>A service this one depends on cannot be reached (HTTP 500, errorCode SERVICE_UNAVAILABLE per the team table).</summary>
public class ServiceUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException), IAppError
{
    public ErrorKind Kind => ErrorKind.ServerError;
    public string ErrorCode => CommonErrorCodes.ServiceUnavailable;
    public string? ErrorField => null;
}
