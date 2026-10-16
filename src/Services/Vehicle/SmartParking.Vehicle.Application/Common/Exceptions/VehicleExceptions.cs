namespace SmartParking.Vehicle.Application.Common.Exceptions;

/// <summary>
/// Typed business exceptions. The API middleware maps each type to an HTTP status
/// (no message matching): NotFound -> 404, Conflict -> 409, BusinessRule -> 400,
/// ServiceUnavailable -> 503.
/// </summary>
public abstract class VehicleException : Exception
{
    protected VehicleException(string message) : base(message) { }
}

public sealed class NotFoundException : VehicleException
{
    public NotFoundException(string message) : base(message) { }
}

public sealed class ConflictException : VehicleException
{
    public ConflictException(string message) : base(message) { }
}

public sealed class BusinessRuleException : VehicleException
{
    public BusinessRuleException(string message) : base(message) { }
}

/// <summary>The input is well-formed but could not be processed (e.g. unreadable certificate image) -> 422.</summary>
public sealed class UnprocessableException : VehicleException
{
    public UnprocessableException(string message) : base(message) { }
}

public sealed class ServiceUnavailableException : VehicleException
{
    public ServiceUnavailableException(string message) : base(message) { }
}

/// <summary>
/// Thrown by the repository when the database rejects a duplicate active plate number
/// (unique index), e.g. two concurrent registrations of the same plate.
/// </summary>
public sealed class DuplicatePlateNumberException : Exception
{
    public DuplicatePlateNumberException(Exception innerException)
        : base("Duplicate active plate number.", innerException) { }
}
