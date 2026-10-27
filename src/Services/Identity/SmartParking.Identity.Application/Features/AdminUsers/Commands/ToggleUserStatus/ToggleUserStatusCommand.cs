using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;

/// <summary>
/// Command kích hoạt hoặc vô hiệu hóa tài khoản người dùng.
/// </summary>
/// <param name="UserId">Mã định danh Guid (chuỗi) hoặc email của tài khoản</param>
/// <param name="IsActive">Trạng thái kích hoạt mới (true: hoạt động, false: vô hiệu hóa)</param>
/// <param name="CurrentAdminId">Mã định danh của Admin đang thực hiện request (dùng cho safeguard)</param>
public record ToggleUserStatusCommand(
    string UserId,
    bool IsActive,
    Guid? CurrentAdminId = null
) : IRequest<ManagedUserDto>;
