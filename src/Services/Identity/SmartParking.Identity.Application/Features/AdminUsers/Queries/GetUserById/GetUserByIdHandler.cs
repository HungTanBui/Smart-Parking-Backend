using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;

/// <summary>
/// Handler xử lý query lấy chi tiết thông tin một tài khoản người dùng.
/// </summary>
public class GetUserByIdHandler : IRequestHandler<GetUserByIdQuery, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Khởi tạo handler với repository người dùng.
    /// </summary>
    /// <param name="userRepository">Repository người dùng</param>
    public GetUserByIdHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Thực thi tìm kiếm tài khoản theo Guid hoặc email và trả về DTO tương ứng.
    /// </summary>
    public async Task<ManagedUserDto> Handle(GetUserByIdQuery request, CancellationToken cancellationToken)
    {
        User? user = null;
        if (Guid.TryParse(request.UserId, out var guid))
        {
            user = await _userRepository.GetByIdAsync(guid, cancellationToken);
        }

        if (user == null)
        {
            user = await _userRepository.GetByEmailAsync(request.UserId, cancellationToken);
        }

        if (user == null)
        {
            throw new NotFoundException(AuthMessages.UserNotFound);
        }

        return new ManagedUserDto(
            user.UserId.ToString(),
            user.Email,
            user.FullName,
            user.PhoneNumber,
            user.Role?.RoleName?.ToLowerInvariant() ?? "user",
            user.Status,
            user.AvatarUrl,
            user.CreatedAt
        );
    }
}
