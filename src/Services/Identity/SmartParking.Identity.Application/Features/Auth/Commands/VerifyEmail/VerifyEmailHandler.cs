using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;

/// <summary>
/// Handler verifying user email addresses using single-use OTP verification codes.
/// </summary>
public class VerifyEmailHandler : IRequestHandler<VerifyEmailCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IVerificationCodeService _verificationCodeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="VerifyEmailHandler"/> class with user repository and verification service.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="verificationCodeService">Service managing verification OTP codes in Redis.</param>
    public VerifyEmailHandler(
        IUserRepository userRepository,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _verificationCodeService = verificationCodeService;
    }

    /// <summary>
    /// Handles the email verification command, validating and consuming the OTP, and marking the email verified.
    /// </summary>
    /// <param name="request">The verify email command containing email and 6-digit verification code.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True indicating successful email verification.</returns>
    public async Task<bool> Handle(VerifyEmailCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.UserNotFound, ErrorCodes.MSG_USER_NOT_FOUND);
        }

        if (user.IsEmailVerified)
        {
            throw new ConflictException(ErrorCodes.EmailAlreadyVerified, ErrorCodes.MSG_EMAIL_ALREADY_VERIFIED);
        }

        // Validate and consume OTP from Redis
        var isCodeValid = await _verificationCodeService.ValidateAndConsumeCodeAsync(
            user.Email,
            request.Code.Trim(),
            cancellationToken);

        if (!isCodeValid)
        {
            throw new BusinessRuleException(ErrorCodes.VerificationCodeInvalidOrExpired, AuthMessages.VerificationCodeInvalidOrExpired);
        }

        user.MarkEmailAsVerified();
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return true;
    }
}
