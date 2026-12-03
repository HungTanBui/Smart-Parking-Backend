using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;

/// <summary>
/// Query lấy danh sách tất cả người dùng có vai trò Quản lý (Manager).
/// </summary>
/// <param name="IsActiveOnly">Tùy chọn chỉ lấy tài khoản đang hoạt động (true: chỉ active, null: tất cả)</param>
public record GetManagersQuery(bool? IsActiveOnly = null) : IRequest<IReadOnlyList<ManagerOptionDto>>;

