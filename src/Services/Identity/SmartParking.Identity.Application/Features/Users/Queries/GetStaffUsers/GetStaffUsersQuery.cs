using MediatR;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

/// <summary>
/// Query lấy danh sách tài khoản nhân viên (Role Staff) có phân trang và bộ lọc theo đặc tả hệ thống.
/// </summary>
/// <param name="Page">Số thứ tự trang (1-based, mặc định: 1)</param>
/// <param name="PageSize">Số nhân sự trên một trang (mặc định: 6)</param>
/// <param name="Search">Tìm theo tên, email, số điện thoại, tên bãi hoặc mã bãi</param>
/// <param name="ParkingLotId">Lọc theo bãi xe đang trực</param>
/// <param name="IsAssigned">true: Đã có bãi trực, false: Chưa phân bãi, null: tất cả</param>
/// <param name="CallerUserId">Mã định danh người gọi truy vấn để giới hạn phạm vi quản lý bãi xe.</param>
/// <param name="CallerRole">Vai trò của người gọi truy vấn (Admin hoặc Manager).</param>
public record GetStaffUsersQuery(
    int Page = 1,
    int PageSize = 6,
    string? Search = null,
    string? ParkingLotId = null,
    bool? IsAssigned = null,
    Guid? CallerUserId = null,
    string? CallerRole = null
) : IRequest<PagedStaffResultDto>;
