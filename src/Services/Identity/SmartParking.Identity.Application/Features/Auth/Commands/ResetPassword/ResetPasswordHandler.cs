using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword;

/// <summary>
/// Handler resetting user passwords via verified single-use OTP codes, updating hash and revoking active sessions.
/// </summary>
public class ResetPasswordHandler : IRequestHandler<ResetPasswordCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IVerificationCodeService _verificationCodeService;
    private readonly IUserSessionService? _userSessionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResetPasswordHandler"/> class with dependencies.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="passwordHasher">Service for hashing newly provided passwords.</param>
    /// <param name="verificationCodeService">Service validating and consuming OTP codes.</param>
    /// <param name="userSessionService">Optional service for revoking active user sessions.</param>
    public ResetPasswordHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IVerificationCodeService verificationCodeService,
        IUserSessionService? userSessionService = null)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _verificationCodeService = verificationCodeService;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Handles the password reset command, consuming the reset code, updating the password hash, marking email verified, and terminating existing sessions.
    /// </summary>
    /// <param name="request">The reset password command containing email, verification code, and new password credentials.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True indicating password was reset successfully.</returns>
    public async Task<bool> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        if (request.NewPassword != request.ConfirmPassword)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, AuthMessages.ConfirmPasswordMismatch);
        }

        if (request.NewPassword.Length < 8)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, AuthMessages.PasswordMinLength);
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.UserNotFound, ErrorCodes.MSG_USER_NOT_FOUND);
        }

        // Validate and consume OTP from Redis / memory
        var isCodeValid = await _verificationCodeService.ValidateAndConsumeCodeAsync(
            $"reset:{user.Email}",
            request.Code.Trim(),
            cancellationToken);

        if (!isCodeValid)
        {
            throw new BusinessRuleException(ErrorCodes.VerificationCodeInvalidOrExpired, AuthMessages.VerificationCodeInvalidOrExpired);
        }

        var newHashedPassword = _passwordHasher.Hash(request.NewPassword);
        user.ChangePassword(newHashedPassword);
        if (!user.IsEmailVerified)
        {
            user.MarkEmailAsVerified();
        }

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // Security requirement: Revoke any existing session upon password reset
        if (_userSessionService != null)
        {
            await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);
        }

        return true;
    }
}
