namespace SmartParking.Identity.Application.Features.AdminUsers.DTOs;

/// <summary>
/// DTO đại diện cho tài khoản người dùng trong màn hình quản trị Admin.
/// </summary>
/// <param name="Id">Mã định danh duy nhất của tài khoản (Guid chuỗi)</param>
/// <param name="Email">Địa chỉ email người dùng</param>
/// <param name="FullName">Họ và tên hiển thị</param>
/// <param name="PhoneNumber">Số điện thoại liên hệ</param>
/// <param name="Role">Tên vai trò phân quyền dạng chữ thường ("admin", "manager", "staff", "user")</param>
/// <param name="IsActive">Trạng thái kích hoạt (true: hoạt động, false: vô hiệu hóa)</param>
/// <param name="AvatarUrl">Đường dẫn ảnh đại diện (nếu có)</param>
/// <param name="CreatedAt">Thời điểm tạo tài khoản</param>
public record ManagedUserDto(
    string Id,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role,
    bool IsActive,
    string? AvatarUrl,
    DateTime CreatedAt
)
{
    /// <summary>
    /// Mã định danh người dùng (alias của Id để tương thích với API gán bãi đỗ cho Manager).
    /// </summary>
    public string UserId => Id;
    public string RoleName => Role;
    public bool Status => IsActive;
}
