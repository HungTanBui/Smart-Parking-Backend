using MediatR;
using SmartParking.Identity.API.Controllers.Base;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.API.Models;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserStats;
using SmartParking.Identity.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// Controller quản lý danh sách người dùng và phân quyền hệ thống dành riêng cho Quản trị viên (Admin).
/// </summary>
[ApiController]
[Route("api/v1/admin/users")]
[Route("api/admin/users")]
[Authorize(Roles = Roles.Admin)]
public class AdminUsersController : ApiControllerBase
{
    /// <summary>
    /// Khởi tạo AdminUsersController với MediatR sender.
    /// </summary>
    /// <param name="sender">MediatR ISender instance</param>
    public AdminUsersController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Lấy danh sách tài khoản người dùng có phân trang, tìm kiếm theo từ khóa và lọc theo vai trò, trạng thái.
    /// </summary>
    /// <param name="page">Số thứ tự trang cần lấy (bắt đầu từ 1, mặc định: 1)</param>
    /// <param name="pageSize">Số lượng tài khoản trên mỗi trang (mặc định: 7)</param>
    /// <param name="search">Từ khóa tìm kiếm (họ tên, email, số điện thoại)</param>
    /// <param name="role">Lọc theo vai trò ("all", "admin", "manager", "staff", "user")</param>
    /// <param name="status">Lọc theo trạng thái ("all", "active", "inactive")</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Danh sách tài khoản người dùng theo phân trang</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedUsersResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 6,
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPagedUsersQuery(page, pageSize, search, role, status);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<PagedUsersResultDto>.Ok(result, "Lấy danh sách tài khoản thành công"));
    }

    /// <summary>
    /// Lấy danh sách tất cả tài khoản có vai trò Quản lý (Manager).
    /// </summary>
    /// <param name="isActiveOnly">Tùy chọn lọc tài khoản đang hoạt động (true: chỉ active, null hoặc bỏ trống: tất cả)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Danh sách tài khoản Manager</returns>
    [HttpGet("managers")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ManagedUserDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetManagers(
        [FromQuery] bool? isActiveOnly = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetManagersQuery(isActiveOnly);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ManagedUserDto>>.Ok(result, "Lấy danh sách quản lý thành công"));
    }

    /// <summary>
    /// Lấy thống kê tổng quan số lượng tài khoản theo từng nhóm vai trò và trạng thái hoạt động.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Dữ liệu thống kê người dùng</returns>
    [HttpGet("stats")]
    [ProducesResponseType(typeof(ApiResponse<UserManagementStatsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(CancellationToken cancellationToken)
    {
        var query = new GetUserStatsQuery();
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<UserManagementStatsDto>.Ok(result, "Lấy thống kê tài khoản thành công"));
    }

    /// <summary>
    /// Lấy thông tin chi tiết một tài khoản người dùng theo ID (Guid hoặc email).
    /// </summary>
    /// <param name="userId">Mã định danh (Guid) hoặc email của tài khoản</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Thông tin chi tiết hồ sơ tài khoản</returns>
    [HttpGet("{userId}")]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserById(string userId, CancellationToken cancellationToken)
    {
        var query = new GetUserByIdQuery(userId);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<ManagedUserDto>.Ok(result, "Lấy thông tin hồ sơ tài khoản thành công"));
    }

    /// <summary>
    /// Tạo mới / Seed tài khoản người dùng với vai trò và trạng thái kích hoạt chỉ định.
    /// </summary>
    /// <param name="request">Thông tin tài khoản mới cần tạo</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Dữ liệu tài khoản vừa tạo thành công</returns>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateUserCommand(
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Password,
            request.Role,
            request.IsActive
        );

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ManagedUserDto>.Ok(result, "Tạo tài khoản mới thành công"));
    }

    /// <summary>
    /// Cập nhật vai trò phân quyền của người dùng (admin, manager, staff, user). Chặn tự hạ quyền của chính Admin.
    /// </summary>
    /// <param name="userId">Mã định danh người dùng</param>
    /// <param name="request">Vai trò mới cần cấp</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Dữ liệu tài khoản với vai trò đã cập nhật</returns>
    [HttpPatch("{userId}/role")]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateRole(string userId, [FromBody] UpdateUserRoleRequest request, CancellationToken cancellationToken)
    {
        var currentAdminId = User.GetUserId();
        var command = new UpdateUserRoleCommand(userId, request.Role, currentAdminId);
        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<ManagedUserDto>.Ok(result, "Cập nhật vai trò thành công"));
    }

    /// <summary>
    /// Kích hoạt hoặc vô hiệu hóa tài khoản người dùng. Chặn tự khóa tài khoản của chính Admin.
    /// </summary>
    /// <param name="userId">Mã định danh người dùng</param>
    /// <param name="request">Trạng thái kích hoạt mới (true: hoạt động, false: vô hiệu hóa)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Dữ liệu tài khoản với trạng thái đã cập nhật</returns>
    [HttpPatch("{userId}/status")]
    [ProducesResponseType(typeof(ApiResponse<ManagedUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ToggleStatus(string userId, [FromBody] ToggleUserStatusRequest request, CancellationToken cancellationToken)
    {
        var currentAdminId = User.GetUserId();
        var command = new ToggleUserStatusCommand(userId, request.IsActive, currentAdminId);
        var result = await Sender.Send(command, cancellationToken);
        var msg = request.IsActive ? "Đã kích hoạt tài khoản thành công" : "Đã vô hiệu hóa tài khoản thành công";
        return Ok(ApiResponse<ManagedUserDto>.Ok(result, msg));
    }

    /// <summary>
    /// Xóa tài khoản người dùng và thu hồi phiên làm việc hiện tại. Chặn tự xóa tài khoản của chính Admin.
    /// </summary>
    /// <param name="userId">Mã định danh người dùng</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Kết quả thực thi</returns>
    [HttpDelete("{userId}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteUser(string userId, CancellationToken cancellationToken)
    {
        var currentAdminId = User.GetUserId();
        var command = new DeleteUserCommand(userId, currentAdminId);
        await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse.SuccessResult("Đã xóa tài khoản người dùng thành công"));
    }
}
