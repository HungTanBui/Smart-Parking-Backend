using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;

/// <summary>
/// Handler changing passwords for authenticated users, verifying current credentials and revoking active sessions.
/// </summary>
public class ChangePasswordHandler : IRequestHandler<ChangePasswordCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IUserSessionService? _userSessionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangePasswordHandler"/> class with dependencies.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="passwordHasher">Service for verifying and hashing passwords.</param>
    /// <param name="userSessionService">Optional service for revoking active sessions upon password change.</param>
    public ChangePasswordHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IUserSessionService? userSessionService = null)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Handles changing password by validating old password, updating hash, and invalidating existing sessions.
    /// </summary>
    /// <param name="request">The change password command containing user ID, old password, and new password.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True indicating password change was successful.</returns>
    public async Task<bool> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.UserNotFound, ErrorCodes.MSG_USER_NOT_FOUND);
        }

        // Account created via Google has no password to verify against
        if (!user.HasPassword)
        {
            throw new BusinessRuleException(ErrorCodes.PasswordNotSet, AuthMessages.ChangePasswordNotSet);
        }

        // Verify current password
        var isOldPasswordValid = _passwordHasher.Verify(request.OldPassword, user.Password!);
        if (!isOldPasswordValid)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidCredentials, UserMessages.CurrentPasswordIncorrect);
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
