using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword;

public class ForgotPasswordHandler : IRequestHandler<ForgotPasswordCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IEmailService _emailService;
    private readonly IVerificationCodeService _verificationCodeService;

    public ForgotPasswordHandler(
        IUserRepository userRepository,
        IEmailService emailService,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _emailService = emailService;
        _verificationCodeService = verificationCodeService;
    }

    public async Task<bool> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            throw new InvalidOperationException("Không tìm thấy tài khoản với email này trong hệ thống.");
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
