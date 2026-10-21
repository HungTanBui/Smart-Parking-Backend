namespace SmartParking.Parking.Application.Common.Exceptions;

/// <summary>The request conflicts with existing data (HTTP 409).</summary>
public class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}

/// <summary>A business rule rejects the request (HTTP 400).</summary>
public class BusinessRuleException : Exception
{
    public BusinessRuleException(string message) : base(message) { }
}

/// <summary>
/// Raised by the persistence layer when a unique index is violated (e.g. two admins creating the same code at once).
/// Handlers translate it into a <see cref="ConflictException"/> with a user-facing message.
/// </summary>
public class UniqueConstraintViolationException : Exception
{
    public UniqueConstraintViolationException(Exception innerException)
        : base("A unique constraint was violated.", innerException) { }
}
