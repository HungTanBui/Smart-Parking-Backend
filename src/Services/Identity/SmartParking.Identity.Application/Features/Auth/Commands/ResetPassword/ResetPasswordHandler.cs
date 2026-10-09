using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword;

public class ResetPasswordHandler : IRequestHandler<ResetPasswordCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IVerificationCodeService _verificationCodeService;

    public ResetPasswordHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _verificationCodeService = verificationCodeService;
    }

    public async Task<bool> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        if (request.NewPassword != request.ConfirmPassword)
        {
            throw new InvalidOperationException("Mật khẩu xác nhận không trùng khớp.");
        }

        if (request.NewPassword.Length < 8)
        {
            throw new InvalidOperationException("Mật khẩu mới phải có tối thiểu 8 ký tự.");
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            throw new InvalidOperationException("Không tìm thấy tài khoản.");
        }

        // Validate and consume OTP from Redis / memory
        var isCodeValid = await _verificationCodeService.ValidateAndConsumeCodeAsync(
            $"reset:{user.Email}",
            request.Code.Trim(),
            cancellationToken);

        if (!isCodeValid)
        {
            throw new InvalidOperationException("Mã xác thực không hợp lệ hoặc đã hết hạn.");
        }

        var newHashedPassword = _passwordHasher.Hash(request.NewPassword);
        user.ChangePassword(newHashedPassword);
        if (!user.IsEmailVerified)
        {
            user.MarkEmailAsVerified();
        }

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return true;
    }
}
