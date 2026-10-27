namespace SmartParking.Identity.Application.Common.Models.Exceptions
{
    /// <summary>
    /// Standard Error Message following Project.CleanArchitecture template with backwards compatibility.
    /// </summary>
    public class ErrorMessage
    {
        public bool Success { get; set; } = false;
        public string? Message { get; set; }
        public string? ErrorCode { get; set; }
        public List<ErrorDetail> ErrorDetails { get; set; } = [];
        public Dictionary<string, string[]>? Errors { get; set; }
    }

    public class ErrorDetail
    {
        public string? ErrorMessage { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorField { get; set; }
    }
}
