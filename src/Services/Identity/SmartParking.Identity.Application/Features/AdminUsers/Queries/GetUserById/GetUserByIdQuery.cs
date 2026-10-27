using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;

/// <summary>
/// Query lấy thông tin chi tiết một tài khoản người dùng theo định danh.
/// </summary>
/// <param name="UserId">Mã định danh Guid (chuỗi) hoặc email của người dùng</param>
public record GetUserByIdQuery(string UserId) : IRequest<ManagedUserDto>;
