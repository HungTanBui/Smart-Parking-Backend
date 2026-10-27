using MediatR;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;

/// <summary>
/// Handler xử lý xóa tài khoản người dùng, kiểm tra safeguard tự xóa và thu hồi phiên Redis.
/// </summary>
public class DeleteUserHandler : IRequestHandler<DeleteUserCommand>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionService _userSessionService;

    /// <summary>
    /// Khởi tạo handler với repository người dùng và session service.
    /// </summary>
    public DeleteUserHandler(
        IUserRepository userRepository,
        IUserSessionService userSessionService)
    {
        _userRepository = userRepository;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Thực thi kiểm tra safeguard, thu hồi session trong Redis và xóa tài khoản khỏi cơ sở dữ liệu.
    /// </summary>
    public async Task Handle(DeleteUserCommand request, CancellationToken cancellationToken)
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

        // Safeguard: Do not allow current logged-in admin to delete themselves
        if (request.CurrentAdminId.HasValue && user.UserId == request.CurrentAdminId.Value)
        {
            throw new InvalidOperationException("SELF_DELETION_FORBIDDEN: Không thể xóa tài khoản bạn đang trực tiếp đăng nhập!");
        }

        await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);

        _userRepository.Delete(user);
        await _userRepository.SaveChangesAsync(cancellationToken);
    }
}
