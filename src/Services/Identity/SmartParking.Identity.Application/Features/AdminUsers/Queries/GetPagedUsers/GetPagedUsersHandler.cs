using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;

/// <summary>
/// Handler xử lý query lấy danh sách tài khoản phân trang.
/// </summary>
public class GetPagedUsersHandler : IRequestHandler<GetPagedUsersQuery, PagedUsersResultDto>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Khởi tạo handler với repository người dùng.
    /// </summary>
    /// <param name="userRepository">Repository người dùng</param>
    public GetPagedUsersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Thực thi truy vấn danh sách người dùng phân trang và ánh xạ sang DTO.
    /// </summary>
    public async Task<PagedUsersResultDto> Handle(GetPagedUsersQuery request, CancellationToken cancellationToken)
    {
        var safePage = request.Page < 1 ? 1 : request.Page;
        var safePageSize = request.PageSize < 1 ? 6 : request.PageSize;

        var (items, totalCount) = await _userRepository.GetPagedAsync(
            safePage,
            safePageSize,
            request.Search,
            request.Role,
            request.Status,
            cancellationToken);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling((double)totalCount / safePageSize);

        var dtos = (items ?? []).Select(u => new ManagedUserDto(
            u.UserId.ToString(),
            u.Email,
            u.FullName,
            u.PhoneNumber,
            u.Role?.RoleName?.ToLowerInvariant() ?? "user",
            u.Status,
            u.AvatarUrl,
            u.CreatedAt
        )).ToList();

        return new PagedUsersResultDto(
            dtos,
            safePage,
            safePageSize,
            totalCount,
            totalPages
        );
    }
}
