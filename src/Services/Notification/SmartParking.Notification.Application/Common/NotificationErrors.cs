using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Notification.Application.Common;

/// <summary>
/// User-facing messages of the Notification service.
/// </summary>
public static class NotificationMessages
{
    public const string ListRetrieved = "Lấy danh sách thông báo thành công.";
    public const string UnreadCountRetrieved = "Lấy số thông báo chưa đọc thành công.";
    public const string MarkedRead = "Đã đánh dấu thông báo là đã đọc.";
    public const string AllMarkedRead = "Đã đánh dấu tất cả thông báo là đã đọc.";
    public const string PreferencesRetrieved = "Lấy cài đặt thông báo thành công.";
    public const string PreferencesUpdated = "Đã lưu cài đặt thông báo.";
    public const string PushConfigRetrieved = "Lấy cấu hình thông báo đẩy thành công.";
    public const string PushDevicesRetrieved = "Lấy danh sách thiết bị nhận thông báo thành công.";
    public const string PushDeviceRegistered = "Đã đăng ký thiết bị nhận thông báo đẩy.";
    public const string PushDeviceDeleted = "Đã xóa thiết bị nhận thông báo đẩy.";
    public const string PushDeviceUnregistered = "Đã hủy đăng ký thiết bị nhận thông báo đẩy.";
    public const string NotificationNotFound = "Không tìm thấy thông báo.";
    public const string PushDeviceNotFound = "Không tìm thấy thiết bị nhận thông báo.";
    public const string Unauthorized = "Chưa xác thực quyền truy cập.";
    public const string ValidationFailed = "Dữ liệu đầu vào không hợp lệ.";
    public const string UnexpectedError = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại sau.";
    public const string DatabaseOperationFailed = "Không thể lưu dữ liệu. Vui lòng thử lại sau.";
}

/// <summary>
/// Machine-readable error codes of the Notification service.
/// </summary>
public static class NotificationErrorCodes
{
    public const string NotificationNotFound = "NOTIFICATION_NOT_FOUND";
    public const string PushDeviceNotFound = "PUSH_DEVICE_NOT_FOUND";
}

/// <summary>
/// Thrown when a notification does not exist or belongs to someone else (HTTP 404).
/// </summary>
public class NotFoundException(string message = NotificationMessages.NotificationNotFound, string errorCode = NotificationErrorCodes.NotificationNotFound)
    : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.NotFound;
    public string ErrorCode { get; } = errorCode;
    public string? ErrorField => null;
}

/// <summary>
/// Thrown when the caller has no usable user id claim (HTTP 401).
/// </summary>
public class UnauthorizedException(string message = NotificationMessages.Unauthorized)
    : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.Unauthorized;
    public string ErrorCode => CommonErrorCodes.Unauthorized;
    public string? ErrorField => null;
}
