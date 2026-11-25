namespace SmartParking.Identity.Application.Common.Constants;

/// <summary>
/// Centralized Vietnamese messages for administrative account management operations and safeguards.
/// </summary>
public static class AdminUserMessages
{
    public const string UserListRetrievedSuccess = "Lấy danh sách tài khoản thành công.";
    public const string ManagerListRetrievedSuccess = "Lấy danh sách quản lý bãi thành công.";
    public const string UserStatsRetrievedSuccess = "Lấy thống kê tài khoản thành công.";
    public const string UserDetailsRetrievedSuccess = "Lấy thông tin tài khoản thành công.";
    public const string UserCreatedSuccess = "Tạo tài khoản thành công.";
    public const string UserRoleUpdatedSuccess = "Cập nhật vai trò thành công.";
    public const string UserActivatedSuccess = "Đã kích hoạt tài khoản.";
    public const string UserDeactivatedSuccess = "Đã vô hiệu hóa tài khoản.";
    public const string UserDeletedSuccess = "Đã xóa tài khoản.";
    public const string UserIdRequired = "Thiếu mã tài khoản.";
    public const string RoleRequired = "Vui lòng chọn vai trò.";
    public const string ReasonRequired = "Vui lòng nhập lý do (5–500 ký tự).";
    public const string RoleInvalid = "Vai trò phải là một trong: admin, manager, staff, user.";
    public const string SelfDeletionForbidden = "Bạn không thể xóa tài khoản quản trị của chính mình.";
    public const string SelfDeactivationForbidden = "Bạn không thể vô hiệu hóa tài khoản quản trị của chính mình.";
    public const string SelfDemotionForbidden = "Bạn không thể hạ vai trò quản trị của chính mình khi đang đăng nhập.";
    public const string HandoverRequired = "Cần bàn giao công việc trước khi xóa tài khoản này.";
}

