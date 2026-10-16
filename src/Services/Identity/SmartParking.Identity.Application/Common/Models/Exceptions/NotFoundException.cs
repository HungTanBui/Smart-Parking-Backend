namespace SmartParking.Identity.Application.Common.Models.Exceptions
{
    /// <summary>
    /// Not Found Exception following Project.CleanArchitecture template.
    /// </summary>
    public class NotFoundException(string? errorCode, string? errorField, string? errorMessage) : Exception(errorMessage)
    {
        public string? ErrorCode { get; set; } = errorCode;
        public string? ErrorField { get; set; } = errorField;
        public string? ErrorMessage { get; set; } = errorMessage;
    }
}
