using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;

public class ResendCodeHandler : IRequestHandler<ResendCodeCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IEmailService _emailService;
    private readonly IVerificationCodeService _verificationCodeService;

    public ResendCodeHandler(
        IUserRepository userRepository,
        IEmailService emailService,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _emailService = emailService;
        _verificationCodeService = verificationCodeService;
    }

    public async Task<bool> Handle(ResendCodeCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            throw new InvalidOperationException(AuthMessages.UserNotFound);
        }

        if (user.IsEmailVerified)
        {
            throw new InvalidOperationException(AuthMessages.EmailAlreadyVerified);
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
