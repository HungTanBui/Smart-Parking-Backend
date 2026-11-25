using SmartParking.Shared.Contracts.Auditing;
using System.Security.Cryptography;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword;

public class ForgotPasswordHandler : IRequestHandler<ForgotPasswordCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IEmailService _emailService;
    private readonly IVerificationCodeService _verificationCodeService;

    private readonly Microsoft.Extensions.Logging.ILogger<ForgotPasswordHandler>? _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ForgotPasswordHandler"/> class.
    /// </summary>
    /// <param name="userRepository">Repository for user data operations.</param>
    /// <param name="emailService">Service for sending transactional emails.</param>
    /// <param name="verificationCodeService">Service for generating and validating verification codes.</param>
    /// <param name="logger">Optional logger instance.</param>
    public ForgotPasswordHandler(
        IUserRepository userRepository,
        IEmailService emailService,
        IVerificationCodeService verificationCodeService,
        Microsoft.Extensions.Logging.ILogger<ForgotPasswordHandler>? logger = null)
    {
        _userRepository = userRepository;
        _emailService = emailService;
        _verificationCodeService = verificationCodeService;
        _logger = logger;
    }

    /// <summary>
    /// Handles the password reset request. Generates and emails an OTP code if the user exists,
    /// or completes silently to prevent email enumeration attacks.
    /// </summary>
    /// <param name="request">Command containing the target user's email.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True to indicate the request was accepted regardless of email existence.</returns>
    public async Task<bool> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            // Do not reveal whether user exists to prevent email enumeration
            _logger?.LogInformation("Password reset requested for non-existent email: {Email}", PiiMask.Email(normalizedEmail));
            return true;
        }

        var resetCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        // Lưu mã OTP đặt lại mật khẩu vào Redis/memory với prefix reset: (15 phút)
        await _verificationCodeService.SaveVerificationCodeAsync(
            $"reset:{user.Email}",
            resetCode,
            TimeSpan.FromMinutes(15),
            cancellationToken);

        // Gửi email chứa mã OTP
        var targetEmail = user.Email;
        var targetFullName = user.FullName;
        _ = Task.Run(async () =>
        {
            try
            {
                await _emailService.SendPasswordResetEmailAsync(targetEmail, targetFullName, resetCode, CancellationToken.None);
            }
            catch
            {
                // Exceptions logged within EmailService
            }
        }, CancellationToken.None);

        return true;
    }
}
