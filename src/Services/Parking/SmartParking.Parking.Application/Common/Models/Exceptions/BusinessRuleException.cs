namespace SmartParking.Parking.Application.Common.Models.Exceptions
{
    /// <summary>
    /// Vi phạm quy tắc nghiệp vụ: request hợp lệ về cú pháp nhưng không thể xử lý
    /// do trạng thái dữ liệu hiện tại (ví dụ: bãi xe chưa được cấu hình tọa độ). Map sang HTTP 422.
    /// </summary>
    public class BusinessRuleException(string? errorCode, string? errorField, string? errorMessage) : Exception(errorMessage)
    {
        public string? ErrorCode { get; set; } = errorCode;
        public string? ErrorField { get; set; } = errorField;
        public string? ErrorMessage { get; set; } = errorMessage;
    }
}
