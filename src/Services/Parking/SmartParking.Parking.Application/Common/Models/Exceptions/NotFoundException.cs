using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.Application.Common.Models.Exceptions
{
    /// <summary>The requested resource does not exist (HTTP 404, errorCode NOT_FOUND unless a specific code is given).</summary>
    public class NotFoundException(string? errorCode, string? errorField, string? errorMessage) : Exception(errorMessage), IAppError
    {
        public ErrorKind Kind => ErrorKind.NotFound;
        public string ErrorCode { get; set; } = errorCode ?? ErrorCodes.CODE_NOT_FOUND;
        public string? ErrorField { get; set; } = errorField;
        public string? ErrorMessage { get; set; } = errorMessage;
    }
}
