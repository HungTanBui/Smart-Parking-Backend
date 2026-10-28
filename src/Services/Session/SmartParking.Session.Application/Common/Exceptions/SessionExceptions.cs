namespace SmartParking.Session.Application.Common.Exceptions;

/// <summary>
/// Thrown when a requested resource is not found. Supports Clean Architecture constructors.
/// </summary>
public class NotFoundException : Exception
{
    public string? ErrorCode { get; set; }
    public string? ErrorField { get; set; }
    public string? ErrorMessage { get; set; }

    public NotFoundException(string message) : base(message)
    {
        ErrorMessage = message;
    }

    public NotFoundException(string? errorCode, string? errorField, string? errorMessage) : base(errorMessage)
    {
        ErrorCode = errorCode;
        ErrorField = errorField;
        ErrorMessage = errorMessage;
    }
}

/// <summary>
/// Thrown when a business conflict occurs (e.g. session already active).
/// </summary>
public class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}

/// <summary>
/// Thrown when a bad request payload or state is encountered.
/// </summary>
public class BadRequestException : Exception
{
    public BadRequestException(string message) : base(message) { }
}
