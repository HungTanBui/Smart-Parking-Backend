using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;

/// <summary>
/// Handler xử lý query lấy danh sách tất cả tài khoản có vai trò Quản lý (Manager).
/// </summary>
public class GetManagersHandler : IRequestHandler<GetManagersQuery, IReadOnlyList<ManagerOptionDto>>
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
    /// <param name="request">Query lấy danh sách Manager với bộ lọc trạng thái hoạt động.</param>
    /// <param name="cancellationToken">Cancellation token cho thao tác bất đồng bộ.</param>
    /// <returns>Danh sách tài khoản Manager.</returns>
    public async Task<IReadOnlyList<ManagerOptionDto>> Handle(GetManagersQuery request, CancellationToken cancellationToken)
    {
        // TODO: Add pagination so this endpoint does not return an unbounded list as the number of managers grows.
        var users = await _userRepository.GetByRoleNameAsync(Roles.Manager, request.IsActiveOnly, cancellationToken);

        return users.Select(u => new ManagerOptionDto(
            u.UserId.ToString(),
            u.Email,
            u.FullName,
            u.Status
        )).ToList();
    }
}

