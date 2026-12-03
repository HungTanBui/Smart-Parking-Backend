using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserStats;

/// <summary>
/// Query lấy tổng hợp số liệu thống kê tài khoản theo vai trò và trạng thái.
/// </summary>
public record GetUserStatsQuery : IRequest<UserManagementStatsDto>;
