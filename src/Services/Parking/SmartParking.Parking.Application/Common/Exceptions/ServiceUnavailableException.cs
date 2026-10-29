namespace SmartParking.Parking.Application.Common.Exceptions;

/// <summary>A service this request depends on (for example Identity) cannot be reached (HTTP 503).</summary>
public class ServiceUnavailableException : Exception
{
    public ServiceUnavailableException(string message) : base(message) { }
}
