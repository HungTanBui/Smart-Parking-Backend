using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;

public class ChangePasswordHandler : IRequestHandler<ChangePasswordCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IUserSessionService? _userSessionService;

    public ChangePasswordHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IUserSessionService? userSessionService = null)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _userSessionService = userSessionService;
    }

    public async Task<bool> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user == null)
        {
            throw new KeyNotFoundException("Không tìm thấy người dùng trong hệ thống (User not found).");
        }

        // Account created via Google has no password to verify against
        if (!user.HasPassword)
        {
            throw new InvalidOperationException(AuthMessages.ChangePasswordNotSet);
        }

        // Verify current password
        var isOldPasswordValid = _passwordHasher.Verify(request.OldPassword, user.Password!);
        if (!isOldPasswordValid)
        {
            throw new InvalidOperationException("Mật khẩu hiện tại không chính xác (Current password is incorrect).");
        }

        // Hash and update new password
        var newHashedPassword = _passwordHasher.Hash(request.NewPassword);
        user.ChangePassword(newHashedPassword);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // Terminate existing active session so re-login is required with new credentials
        if (_userSessionService != null)
        {
            await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);
        }

        return true;
    }
}
