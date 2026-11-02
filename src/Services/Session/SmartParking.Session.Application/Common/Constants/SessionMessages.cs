namespace SmartParking.Session.Application.Common.Constants;

/// <summary>
/// Centralized Vietnamese message strings and error constants for the Session service.
/// </summary>
public static class SessionMessages
{
    public const string ParkingServiceUnavailableForSlot = "Không thể kết nối đến dịch vụ bãi xe khi xếp ô {0}. Vui lòng thử lại sau.";
    public const string InvalidInputValue = "Giá trị nhập không hợp lệ.";
    public const string ValidationFailed = "Dữ liệu đầu vào không hợp lệ.";
    public const string SessionNotFound = "Không tìm thấy phiên đỗ xe đang hoạt động.";
    public const string SessionDetailNotFound = "Không tìm thấy thông tin chi tiết phiên đỗ xe.";
    public const string SessionImageNotFound = "Không tìm thấy hình ảnh của phiên đỗ xe.";
    public const string InvalidImageUpload = "Vui lòng tải lên tệp ảnh hợp lệ.";
    public const string PlateAlreadyActive = "Biển số xe đang có phiên đỗ xe hoạt động trong hệ thống.";
    public const string SlotAlreadyOccupied = "Vị trí đỗ xe đã có xe khác đỗ.";
    public const string StaffNotAssignedToLot = "Nhân viên không có quyền trực ca hoặc chưa được phân công tại bãi đỗ xe này (STAFF_NOT_ASSIGNED_TO_LOT).";
    public const string InternalServerError = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại.";
    public const string CheckInSuccess = "Cho xe vào bãi thành công.";
    public const string CheckOutSuccess = "Cho xe ra bãi thành công.";
    public const string RecognitionSuccess = "Xử lý nhận diện ảnh hoàn tất.";
    public const string Forbidden = "Bạn không có quyền thực hiện thao tác này.";
}
