namespace SmartParking.Identity.Application.Features.AdminUsers.DTOs;

/// <summary>
/// DTO chứa danh sách tài khoản phân trang cùng thông số trang hiện tại.
/// </summary>
/// <param name="Items">Danh sách tài khoản trong trang hiện tại</param>
/// <param name="Page">Số thứ tự trang hiện tại</param>
/// <param name="PageSize">Số lượng phần tử trên mỗi trang</param>
/// <param name="TotalCount">Tổng số tài khoản thỏa mãn bộ lọc</param>
/// <param name="TotalPages">Tổng số trang</param>
public record PagedUsersResultDto(
    IReadOnlyList<ManagedUserDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
