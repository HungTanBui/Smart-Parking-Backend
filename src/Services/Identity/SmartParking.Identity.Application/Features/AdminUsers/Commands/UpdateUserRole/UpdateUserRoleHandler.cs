using MediatR;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;

/// <summary>
/// Handler xử lý cập nhật vai trò phân quyền người dùng và kiểm tra safeguard tự hạ quyền.
/// </summary>
public class UpdateUserRoleHandler : IRequestHandler<UpdateUserRoleCommand, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;

    /// <summary>
    /// Khởi tạo handler với repository người dùng và vai trò.
    /// </summary>
    public UpdateUserRoleHandler(
        IUserRepository userRepository,
        IRoleRepository roleRepository)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
    }

    /// <summary>
    /// Thực thi kiểm tra safeguard, gán vai trò mới và lưu thay đổi vào cơ sở dữ liệu.
    /// </summary>
    public async Task<ManagedUserDto> Handle(UpdateUserRoleCommand request, CancellationToken cancellationToken)
    {
        User? user = null;
        if (Guid.TryParse(request.UserId, out var guid))
        {
            user = await _userRepository.GetByIdAsync(guid, cancellationToken);
        }

        if (user == null)
        {
            user = await _userRepository.GetByEmailAsync(request.UserId, cancellationToken);
        }

        if (user == null)
        {
            throw new NotFoundException($"Không tìm thấy tài khoản người dùng: {request.UserId}");
        }

        var normalizedRole = request.Role.Trim().ToLowerInvariant();

        // Safeguard: Do not allow current logged-in admin to demote themselves
        if (request.CurrentAdminId.HasValue && user.UserId == request.CurrentAdminId.Value && normalizedRole != "admin")
        {
            throw new InvalidOperationException("SELF_DEMOTION_FORBIDDEN: Không thể tự hạ vai trò Admin của chính tài khoản bạn đang đăng nhập!");
        }

        var roleId = ResolveRoleId(normalizedRole);
        var role = await _roleRepository.GetByIdAsync(roleId, cancellationToken);
        if (role == null)
        {
            throw new InvalidOperationException($"Không tìm thấy vai trò với Id: {roleId}");
        }

        user.AssignRole(roleId);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return new ManagedUserDto(
            user.UserId.ToString(),
            user.Email,
            user.FullName,
            user.PhoneNumber,
            role.RoleName.ToLowerInvariant(),
            user.Status,
            user.AvatarUrl,
            user.CreatedAt
        );
    }

    private static int ResolveRoleId(string roleName)
    {
        return roleName.Trim().ToLowerInvariant() switch
        {
            "admin" => Roles.AdminId,
            "manager" => Roles.ManagerId,
            "staff" => Roles.StaffId,
            _ => Roles.UserId
        };
    }
}
