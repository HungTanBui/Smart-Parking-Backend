using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Identity.Application.Common.Models.Exceptions;

/// <summary>
/// Base not found exception inheriting from IdentityException for unified error handling.
/// </summary>
public class NotFoundException : SmartParking.Identity.Application.Common.Exceptions.IdentityException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotFoundException"/> class with an error message.
    /// </summary>
    /// <param name="errorMessage">The human-readable error description.</param>
    public NotFoundException(string? errorMessage)
        : this(ErrorCodes.NotFound, "id", errorMessage)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NotFoundException"/> class with error code, error field, and error message.
    /// </summary>
    /// <param name="errorCode">The machine-readable UPPER_SNAKE_CASE error code.</param>
    /// <param name="errorField">Optional field or parameter name causing the error.</param>
    /// <param name="errorMessage">The human-readable error description.</param>
    public NotFoundException(string? errorCode, string? errorField, string? errorMessage)
        : base(errorCode ?? ErrorCodes.NotFound, errorMessage ?? "Không tìm thấy dữ liệu.", errorField)
    {
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Gets the error message for legacy test assertions.
    /// </summary>
    /// <inheritdoc />
    public override ErrorKind Kind => ErrorKind.NotFound;

    public string? ErrorMessage { get; }
}
