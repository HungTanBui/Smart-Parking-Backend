using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

/// <summary>
/// Handler authenticating users using email and password credentials with account lockout protection.
/// </summary>
public class LoginHandler : IRequestHandler<LoginCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAuthTokenIssuer _authTokenIssuer;
    private readonly IAccountLockoutService? _lockoutService;

    /// <summary>
    /// Initializes a new instance of the <see cref="LoginHandler"/> class with repositories and authentication services.
    /// </summary>
    /// <param name="userRepository">Repository for user data lookup.</param>
    /// <param name="passwordHasher">Service for verifying hashed passwords.</param>
    /// <param name="authTokenIssuer">Service issuing JWT and refresh tokens.</param>
    /// <param name="lockoutService">Optional service preventing brute-force login attacks.</param>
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

    /// <summary>
    /// Handles user authentication, validating lockout status, credentials, active status, and email verification.
    /// </summary>
    /// <param name="request">The login command containing email, password, and client telemetry.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A login result containing authentication tokens and user profile information.</returns>
    public async Task<LoginResult> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        if (_lockoutService != null && await _lockoutService.IsLockedOutAsync(normalizedEmail, cancellationToken))
        {
            throw new TooManyRequestsException(ErrorCodes.AccountLocked, AuthMessages.AccountLocked);
        }

        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user == null)
        {
            if (_lockoutService != null)
            {
                await _lockoutService.RecordFailedAttemptAsync(normalizedEmail, cancellationToken);
            }
            throw new UnauthorizedException(ErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials);
        }

        // Account created via Google has no password yet
        if (!user.HasPassword)
        {
            throw new BusinessRuleException(ErrorCodes.PasswordNotSet, AuthMessages.PasswordNotSet);
        }

        var isPasswordValid = _passwordHasher.Verify(request.Password, user.Password!);
        if (!isPasswordValid)
        {
            if (_lockoutService != null)
            {
                var isLocked = await _lockoutService.RecordFailedAttemptAsync(normalizedEmail, cancellationToken);
                if (isLocked)
                {
                    throw new TooManyRequestsException(ErrorCodes.AccountLocked, AuthMessages.AccountLocked);
                }
            }
            throw new UnauthorizedException(ErrorCodes.InvalidCredentials, AuthMessages.InvalidCredentials);
        }

        if (!user.Status)
        {
            throw new ForbiddenException(ErrorCodes.AccountDeactivated, AuthMessages.AccountDeactivated);
        }

        if (!user.IsEmailVerified)
        {
            throw new ForbiddenException(ErrorCodes.EmailNotVerified, AuthMessages.EmailNotVerified);
        }

        if (_lockoutService != null)
        {
            await _lockoutService.ResetFailedAttemptsAsync(normalizedEmail, cancellationToken);
        }

        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }
}
