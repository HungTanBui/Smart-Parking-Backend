namespace SmartParking.Identity.Application.Features.AdminUsers.DTOs;

/// <summary>
/// DTO chứa các số liệu thống kê tổng quan phục vụ các thẻ KPI trong trang Quản lý người dùng.
/// </summary>
/// <param name="TotalUsers">Tổng số lượng tài khoản trong hệ thống</param>
/// <param name="ActiveUsers">Số lượng tài khoản đang hoạt động</param>
/// <param name="InactiveUsers">Số lượng tài khoản đã bị vô hiệu hóa</param>
/// <param name="AdminCount">Số lượng tài khoản có vai trò Quản trị viên (Admin)</param>
/// <param name="ManagerCount">Số lượng tài khoản có vai trò Quản lý (Manager)</param>
/// <param name="StaffCount">Số lượng tài khoản có vai trò Nhân viên (Staff)</param>
/// <param name="CustomerCount">Số lượng tài khoản có vai trò Khách hàng (User)</param>
public record UserManagementStatsDto(
    int TotalUsers,
    int ActiveUsers,
    int InactiveUsers,
    int AdminCount,
    int ManagerCount,
    int StaffCount,
    int CustomerCount
);
