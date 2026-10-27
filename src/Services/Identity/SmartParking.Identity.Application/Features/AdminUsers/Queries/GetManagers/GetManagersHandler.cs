using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;

/// <summary>
/// Handler xử lý query lấy danh sách tất cả tài khoản có vai trò Quản lý (Manager).
/// </summary>
public class GetManagersHandler : IRequestHandler<GetManagersQuery, IReadOnlyList<ManagedUserDto>>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Khởi tạo handler với repository người dùng.
    /// </summary>
    /// <param name="userRepository">Repository người dùng</param>
    public GetManagersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Thực thi lấy tất cả người dùng có vai trò Manager và chuyển sang DTO.
    /// </summary>
    public async Task<IReadOnlyList<ManagedUserDto>> Handle(GetManagersQuery request, CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetByRoleNameAsync(Roles.Manager, request.IsActiveOnly, cancellationToken);

        return users.Select(u => new ManagedUserDto(
            u.UserId.ToString(),
            u.Email,
            u.FullName,
            u.PhoneNumber,
            u.Role?.RoleName?.ToLowerInvariant() ?? "manager",
            u.Status,
            u.AvatarUrl,
            u.CreatedAt
        )).ToList();
    }
}

