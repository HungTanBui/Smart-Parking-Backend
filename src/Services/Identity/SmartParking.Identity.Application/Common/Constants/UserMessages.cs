namespace SmartParking.Identity.Application.Common.Constants;

/// <summary>
/// Centralized Vietnamese messages for user profile management and password changes.
/// </summary>
public static class UserMessages
{
    public const string ProfileRetrievedSuccess = "Lấy thông tin tài khoản thành công.";
    public const string ProfileUpdatedSuccess = "Cập nhật thông tin tài khoản thành công.";
    public const string StaffListRetrievedSuccess = "Lấy danh sách nhân viên vận hành thành công.";
    public const string StaffProfileUpdatedSuccess = "Cập nhật thông tin nhân viên thành công.";
    public const string OnlyStaffCanBeManaged = "Quản lý bãi chỉ được cập nhật tài khoản nhân viên.";
    public const string StaffNotInManagedLot = "Bạn chỉ được sửa thông tin nhân viên đang làm ở bãi do bạn quản lý.";
    public const string StaffAssignmentLookupFailed = "Chưa kiểm tra được phân công bãi của nhân viên lúc này. Vui lòng thử lại sau.";
    public const string StaffEmailChangeNotAllowed = "Không thể đổi email nhân viên tại đây. Nhân viên tự đổi trong hồ sơ.";
    public const string InvalidAvatarUrl = "Đường dẫn ảnh đại diện phải là liên kết HTTPS hợp lệ.";
    public const string UnsupportedImageFormat = "Định dạng ảnh không được hỗ trợ. Vui lòng dùng ảnh JPEG, PNG, GIF hoặc WebP.";
    public const string ImageStorageFailed = "Chưa lưu được ảnh lúc này. Vui lòng thử lại sau.";
    public const string InvalidAvatarData = "Dữ liệu ảnh đại diện không hợp lệ. Vui lòng chọn lại ảnh.";
    public const string AvatarTooLarge = "Ảnh đại diện không được lớn hơn 5 MB.";
    public const string FullNameMinLength = "Họ tên phải có ít nhất 2 ký tự.";
    public const string PhoneNumberInvalid = "Số điện thoại phải gồm 8 đến 15 chữ số.";
    public const string EmailMaxLength = "Email không được dài quá 256 ký tự.";
    public const string UserIdRequired = "Thiếu mã tài khoản. Vui lòng đăng nhập lại.";
    public const string CurrentPasswordRequired = "Vui lòng nhập mật khẩu hiện tại.";
    public const string CurrentPasswordIncorrect = "Mật khẩu hiện tại không chính xác.";
    public const string NewPasswordCannotBeSame = "Mật khẩu mới phải khác mật khẩu hiện tại.";
    public const string PasswordChangeSuccess = "Đổi mật khẩu thành công.";
}

