using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;

/// <summary>
/// Command cập nhật vai trò phân quyền người dùng.
/// </summary>
/// <param name="UserId">Mã định danh Guid (chuỗi) hoặc email của tài khoản</param>
/// <param name="Role">Vai trò mới ("admin", "manager", "staff", "user")</param>
/// <param name="CurrentAdminId">Mã định danh của Admin đang thực hiện request (dùng cho safeguard)</param>
public record UpdateUserRoleCommand(
    string UserId,
    string Role,
    Guid? CurrentAdminId = null
) : IRequest<ManagedUserDto>;
