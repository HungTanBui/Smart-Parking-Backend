using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;

/// <summary>
/// Command tạo mới hoặc seed tài khoản người dùng với vai trò chỉ định.
/// </summary>
/// <param name="FullName">Họ và tên đầy đủ</param>
/// <param name="Email">Địa chỉ email đăng nhập</param>
/// <param name="PhoneNumber">Số điện thoại liên hệ (tùy chọn)</param>
/// <param name="Password">Mật khẩu khởi tạo (nếu để trống, dùng mật khẩu mặc định "Password@123")</param>
/// <param name="Role">Vai trò được cấp ("admin", "manager", "staff", "user")</param>
/// <param name="IsActive">Trạng thái kích hoạt ban đầu (mặc định: true)</param>
public record CreateUserCommand(
    string FullName,
    string Email,
    string? PhoneNumber,
    string? Password,
    string Role,
    bool IsActive = true
) : IRequest<ManagedUserDto>;
