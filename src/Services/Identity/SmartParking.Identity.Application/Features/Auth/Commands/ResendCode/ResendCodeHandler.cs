using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;

/// <summary>
/// Handler resending email verification codes for unverified user accounts.
/// </summary>
public class ResendCodeHandler : IRequestHandler<ResendCodeCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IEmailService _emailService;
    private readonly IVerificationCodeService _verificationCodeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResendCodeHandler"/> class with repositories and mail services.
    /// </summary>
    /// <param name="userRepository">Repository for user data lookup.</param>
    /// <param name="emailService">Service for dispatching verification emails.</param>
    /// <param name="verificationCodeService">Service managing verification OTP codes in Redis.</param>
    public ResendCodeHandler(
        IUserRepository userRepository,
        IEmailService emailService,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _emailService = emailService;
        _verificationCodeService = verificationCodeService;
    }

    /// <summary>
    /// Handles the resend verification code request by generating a new 6-digit OTP, saving it to Redis, and dispatching an email.
    /// </summary>
    /// <param name="request">The resend code command containing user email address.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True when a code was sent, and also when the email is not registered (no email is sent then).</returns>
    public async Task<bool> Handle(ResendCodeCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        // Same reply as a real resend, so the endpoint cannot be used to find out which emails are registered
        if (user == null)
        {
            return true;
        }

        if (user.IsEmailVerified)
        {
            throw new ConflictException(ErrorCodes.EmailAlreadyVerified, ErrorCodes.MSG_EMAIL_ALREADY_VERIFIED);
        }

        var newCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        // Save OTP to Redis with 15 mins expiry (no DB write needed)
        await _verificationCodeService.SaveVerificationCodeAsync(
            user.Email,
            newCode,
            TimeSpan.FromMinutes(15),
            cancellationToken);

        // Fire-and-forget email sending in background task without awaiting SMTP
        var targetEmail = user.Email;
        var targetFullName = user.FullName;
        _ = Task.Run(async () =>
        {
            try
            {
                await _emailService.SendVerificationEmailAsync(targetEmail, targetFullName, newCode, CancellationToken.None);
            }
            catch
            {
                // Any exception is logged within EmailService
            }
        }, CancellationToken.None);

        return true;
    }
}
