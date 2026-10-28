using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

public class LoginHandler : IRequestHandler<LoginCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAuthTokenIssuer _authTokenIssuer;
    private readonly IAccountLockoutService? _lockoutService;

    /// <summary>
    /// Initializes a new instance of the LoginHandler class.
    /// </summary>
    /// <param name="userRepository">The user repository.</param>
    /// <param name="passwordHasher">The password hashing service.</param>
    /// <param name="authTokenIssuer">The JWT token issuing service.</param>
    /// <param name="lockoutService">Optional account lockout service for brute-force prevention.</param>
    public LoginHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IAuthTokenIssuer authTokenIssuer,
        IAccountLockoutService? lockoutService = null)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _authTokenIssuer = authTokenIssuer;
        _lockoutService = lockoutService;
    }

    public async Task<LoginResult> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        if (_lockoutService != null && await _lockoutService.IsLockedOutAsync(normalizedEmail, cancellationToken))
        {
            throw new InvalidOperationException("Tài khoản của bạn tạm thời bị khóa do nhập sai mật khẩu quá nhiều lần. Vui lòng thử lại sau 15 phút hoặc sử dụng tính năng quên mật khẩu.");
        }

        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user == null)
        {
            if (_lockoutService != null)
            {
                await _lockoutService.RecordFailedAttemptAsync(normalizedEmail, cancellationToken);
            }
            throw new InvalidOperationException(AuthMessages.InvalidCredentials);
        }

        // Account created via Google has no password yet
        if (!user.HasPassword)
        {
            throw new InvalidOperationException(AuthMessages.PasswordNotSet);
        }

        var isPasswordValid = _passwordHasher.Verify(request.Password, user.Password!);
        if (!isPasswordValid)
        {
            if (_lockoutService != null)
            {
                var isLocked = await _lockoutService.RecordFailedAttemptAsync(normalizedEmail, cancellationToken);
                if (isLocked)
                {
                    throw new InvalidOperationException("Tài khoản của bạn đã bị khóa tạm thời do nhập sai mật khẩu quá 5 lần. Vui lòng thử lại sau 15 phút.");
                }
            }
            throw new InvalidOperationException(AuthMessages.InvalidCredentials);
        }

        if (!user.Status)
        {
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        if (!user.IsEmailVerified)
        {
            throw new InvalidOperationException(AuthMessages.EmailNotVerified);
        }

        if (_lockoutService != null)
        {
            await _lockoutService.ResetFailedAttemptsAsync(normalizedEmail, cancellationToken);
        }

        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }
}
