using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Workforce.Application.Common.Models.Exceptions
{
    /// <summary>
    /// Vi phạm quy tắc nghiệp vụ có mã lỗi và trường lỗi riêng (ví dụ: nhân viên không đủ điều kiện phân công).
    /// Map sang HTTP 400; client phân biệt bằng errorCode.
    /// </summary>
    public class BusinessRuleException(string? errorCode, string? errorField, string? errorMessage) : Exception(errorMessage), IAppError
    {
        public ErrorKind Kind => ErrorKind.BadRequest;
        public string ErrorCode { get; set; } = errorCode ?? CommonErrorCodes.BadRequest;
        public string? ErrorField { get; set; } = errorField;
        public string? ErrorMessage { get; set; } = errorMessage;
    }
}
