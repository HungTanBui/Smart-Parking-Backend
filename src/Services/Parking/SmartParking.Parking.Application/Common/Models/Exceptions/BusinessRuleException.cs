using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.Application.Common.Models.Exceptions
{
    /// <summary>
    /// Business rule violation carrying a machine-readable error code and optional target field.
    /// Maps to HTTP 400; clients distinguish causes via <see cref="ErrorCode"/>.
    /// </summary>
    public class BusinessRuleException(string? errorCode, string? errorField, string? errorMessage) : Exception(errorMessage), IAppError
    {
        public ErrorKind Kind => ErrorKind.BadRequest;
        public string ErrorCode { get; set; } = errorCode ?? ErrorCodes.CODE_BAD_REQUEST;
        public string? ErrorField { get; set; } = errorField;
        public string? ErrorMessage { get; set; } = errorMessage;
    }
}
