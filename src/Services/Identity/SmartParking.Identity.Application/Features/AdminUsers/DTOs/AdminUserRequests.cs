namespace SmartParking.Identity.Application.Features.AdminUsers.DTOs;

/// <summary>
/// Yêu cầu tạo mới tài khoản người dùng từ Admin.
/// </summary>
public class CreateUserRequest
{
    /// <summary>Họ và tên đầy đủ của người dùng.</summary>
    public string FullName { get; set; } = string.Empty;

    /// <summary>Địa chỉ email đăng nhập (duy nhất trong hệ thống).</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Số điện thoại liên hệ (tùy chọn).</summary>
    public string? PhoneNumber { get; set; }

    /// <summary>Mật khẩu khởi tạo (nếu để trống, hệ thống dùng mật khẩu mặc định "Password@123").</summary>
    public string? Password { get; set; }

    /// <summary>Vai trò phân quyền ("admin", "manager", "staff", "user", mặc định: "user").</summary>
    public string Role { get; set; } = "user";

    /// <summary>Trạng thái kích hoạt ban đầu (mặc định: true).</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Yêu cầu cập nhật vai trò phân quyền người dùng.
/// </summary>
public class UpdateUserRoleRequest
{
    /// <summary>Vai trò mới cần cấp ("admin", "manager", "staff", "user").</summary>
    public string Role { get; set; } = string.Empty;
}

/// <summary>
/// Yêu cầu kích hoạt hoặc vô hiệu hóa tài khoản người dùng.
/// </summary>
public class ToggleUserStatusRequest
{
    /// <summary>Trạng thái kích hoạt (true: kích hoạt, false: vô hiệu hóa).</summary>
    public bool IsActive { get; set; }
}
