namespace SmartParking.Session.Application.Common.Constants;

/// <summary>
/// Centralized Vietnamese message strings and error constants for the Session service.
/// </summary>
public static partial class SessionMessages
{
    public const string ParkingServiceUnavailableForSlot = "Không thể kết nối đến dịch vụ bãi xe khi xếp ô {0}. Vui lòng thử lại sau.";
    public const string InvalidInputValue = "Giá trị nhập không hợp lệ.";
    public const string ValidationFailed = "Dữ liệu đầu vào không hợp lệ.";
    public const string SessionNotFound = "Không tìm thấy phiên đỗ xe đang hoạt động.";
    public const string TicketNotFound = "Không tìm thấy vé gửi xe.";
    public const string TicketSuccess = "Lấy vé gửi xe thành công.";
    public const string SessionDetailNotFound = "Không tìm thấy thông tin chi tiết phiên đỗ xe.";
    public const string SessionImageNotFound = "Không tìm thấy hình ảnh của phiên đỗ xe.";
    public const string InvalidImageUpload = "Vui lòng tải lên tệp ảnh hợp lệ.";
    public const string PlateAlreadyActive = "Biển số xe đang có phiên đỗ xe hoạt động trong hệ thống.";
    public const string SlotAlreadyOccupied = "Vị trí đỗ xe đã có xe khác đỗ.";
    public const string StaffNotAssignedToLot = "Nhân viên không có quyền trực ca hoặc chưa được phân công tại bãi đỗ xe này.";
    public const string InternalServerError = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại.";
    public const string CheckInSuccess = "Cho xe vào bãi thành công.";
    public const string CheckOutSuccess = "Cho xe ra bãi thành công.";
    public const string RecognitionSuccess = "Xử lý nhận diện ảnh hoàn tất.";
    public const string Forbidden = "Bạn không có quyền thực hiện thao tác này.";
    public const string LotIdRequired = "Vui lòng chọn bãi đỗ xe đang trực trước khi thao tác.";
    public const string LotNotManagedByUser = "Bạn không quản lý bãi đỗ xe này.";
    public const string LotOwnershipCheckUnavailable = "Không thể kiểm tra quyền quản lý bãi đỗ xe. Vui lòng thử lại sau.";
    public const string PlateMismatch = "Biển số xe ra không khớp với biển số lúc vào. Kiểm tra lại xe hoặc xác nhận cho xe ra nếu chắc chắn đúng phiên.";
    public const string InvalidImageFormat = "Ảnh phải là tệp JPEG hoặc PNG hợp lệ.";
    public const string FeeOverrideNegative = "Phí gửi xe không được nhỏ hơn 0.";
    public const string ExitTicketRequired = "Xe vãng lai: nhập 6 ký tự cuối của vé gửi xe (SES-...) hoặc chọn Khách mất vé.";
    public const string ExitTicketMismatch = "Số vé không khớp với xe này. Kiểm tra lại vé của khách.";
    public const string MonthlyPassCodeRequired = "Xe vé tháng: nhập 6 số cuối của mã vé tháng (SUB-...) trong ứng dụng của khách.";
    public const string MonthlyPassCodeMismatch = "Mã vé tháng không khớp với xe này. Kiểm tra lại mã trong app của khách.";
    public const string ExitCodeTooLong = "Số vé tối đa 32 ký tự.";
    public const string LostTicketReasonTooLong = "Lý do mất vé tối đa 200 ký tự.";
    public const string FeeOverrideReasonTooLong = "Lý do chỉnh phí tối đa 200 ký tự.";
}
