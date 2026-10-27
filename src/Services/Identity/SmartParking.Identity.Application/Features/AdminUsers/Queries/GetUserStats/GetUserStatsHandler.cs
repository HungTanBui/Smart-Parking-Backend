using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserStats;

/// <summary>
/// Handler xử lý query lấy thống kê số lượng tài khoản theo vai trò và trạng thái.
/// </summary>
public class GetUserStatsHandler : IRequestHandler<GetUserStatsQuery, UserManagementStatsDto>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Khởi tạo handler với repository người dùng.
    /// </summary>
    /// <param name="userRepository">Repository người dùng</param>
    public GetUserStatsHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Thực thi lấy số liệu thống kê tài khoản từ repository.
    /// </summary>
    public async Task<UserManagementStatsDto> Handle(GetUserStatsQuery request, CancellationToken cancellationToken)
    {
        var stats = await _userRepository.GetStatsAsync(cancellationToken);

        return new UserManagementStatsDto(
            stats.TotalUsers,
            stats.ActiveUsers,
            stats.InactiveUsers,
            stats.AdminCount,
            stats.ManagerCount,
            stats.StaffCount,
            stats.CustomerCount
        );
    }
}
