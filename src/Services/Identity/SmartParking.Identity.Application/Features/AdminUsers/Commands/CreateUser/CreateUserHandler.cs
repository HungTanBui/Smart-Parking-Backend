using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;

/// <summary>
/// Handler xử lý việc tạo mới tài khoản người dùng từ Admin.
/// </summary>
public class CreateUserHandler : IRequestHandler<CreateUserCommand, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// Khởi tạo handler với các dependency cần thiết.
    /// </summary>
    public CreateUserHandler(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IPasswordHasher passwordHasher)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// Thực thi kiểm tra trùng lặp email, băm mật khẩu, tạo thực thể User và lưu vào cơ sở dữ liệu.
    /// </summary>
    public async Task<ManagedUserDto> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        if (await _userRepository.ExistsByEmailAsync(normalizedEmail, cancellationToken))
        {
            throw new InvalidOperationException(AuthMessages.EmailAlreadyInUse);
        }

        var roleId = ResolveRoleId(request.Role);
        var role = await _roleRepository.GetByIdAsync(roleId, cancellationToken);
        if (role == null)
        {
            throw new InvalidOperationException($"Không tìm thấy vai trò với Id: {roleId}");
        }

        var rawPassword = string.IsNullOrWhiteSpace(request.Password) ? "Password@123" : request.Password.Trim();
        var passwordHash = _passwordHasher.Hash(rawPassword);

        var user = User.CreateByAdmin(
            email: normalizedEmail,
            passwordHash: passwordHash,
            fullName: request.FullName,
            phoneNumber: request.PhoneNumber,
            roleId: roleId,
            isActive: request.IsActive
        );

        await _userRepository.AddAsync(user, cancellationToken);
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
