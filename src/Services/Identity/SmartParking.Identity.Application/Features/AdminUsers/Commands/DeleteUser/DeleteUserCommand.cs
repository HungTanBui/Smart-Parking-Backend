using MediatR;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;

/// <summary>
/// Command xóa tài khoản người dùng khỏi hệ thống.
/// </summary>
/// <param name="UserId">Mã định danh Guid (chuỗi) hoặc email của tài khoản cần xóa</param>
/// <param name="CurrentAdminId">Mã định danh của Admin đang thực hiện request (dùng cho safeguard)</param>
public record DeleteUserCommand(
    string UserId,
    Guid? CurrentAdminId = null
) : IRequest;
