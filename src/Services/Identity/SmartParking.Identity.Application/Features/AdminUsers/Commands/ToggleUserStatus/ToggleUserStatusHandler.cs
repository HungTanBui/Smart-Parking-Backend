using MediatR;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;

/// <summary>
/// Handler xử lý bật/tắt kích hoạt tài khoản, kiểm tra safeguard tự khóa và thu hồi session Redis.
/// </summary>
public class ToggleUserStatusHandler : IRequestHandler<ToggleUserStatusCommand, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionService _userSessionService;

    /// <summary>
    /// Khởi tạo handler với repository người dùng và session service.
    /// </summary>
    public ToggleUserStatusHandler(
        IUserRepository userRepository,
        IUserSessionService userSessionService)
    {
        _userRepository = userRepository;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Thực thi kiểm tra safeguard, cập nhật trạng thái, thu hồi session nếu vô hiệu hóa và lưu thay đổi.
    /// </summary>
    public async Task<ManagedUserDto> Handle(ToggleUserStatusCommand request, CancellationToken cancellationToken)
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
            throw new NotFoundException($"Không tìm thấy tài khoản người dùng: {request.UserId}");
        }

        // Safeguard: Do not allow current logged-in admin to deactivate themselves
        if (request.CurrentAdminId.HasValue && user.UserId == request.CurrentAdminId.Value && !request.IsActive)
        {
            throw new InvalidOperationException("SELF_DEACTIVATION_FORBIDDEN: Không thể vô hiệu hóa tài khoản bạn đang trực tiếp đăng nhập!");
        }

        user.SetStatus(request.IsActive);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // If deactivated, revoke their current active session and refresh token immediately
        if (!request.IsActive)
        {
            await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);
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
