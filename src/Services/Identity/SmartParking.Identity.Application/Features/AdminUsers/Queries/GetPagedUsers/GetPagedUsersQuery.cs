using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;

/// <summary>
/// Query lấy danh sách tài khoản người dùng có phân trang và bộ lọc.
/// </summary>
/// <param name="Page">Số thứ tự trang cần lấy (bắt đầu từ 1, mặc định: 1)</param>
/// <param name="PageSize">Số lượng tài khoản trên mỗi trang (mặc định: 7)</param>
/// <param name="Search">Từ khóa tìm kiếm theo tên, email hoặc số điện thoại</param>
/// <param name="Role">Bộ lọc vai trò ("all", "admin", "manager", "staff", "user")</param>
/// <param name="Status">Bộ lọc trạng thái ("all", "active", "inactive")</param>
public record GetPagedUsersQuery(
    int Page = 1,
    int PageSize = 7,
    string? Search = null,
    string? Role = null,
    string? Status = null
) : IRequest<PagedUsersResultDto>;
