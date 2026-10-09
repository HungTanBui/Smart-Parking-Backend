using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;

public class VerifyResetCodeHandler : IRequestHandler<VerifyResetCodeCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IVerificationCodeService _verificationCodeService;

    public VerifyResetCodeHandler(
        IUserRepository userRepository,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _verificationCodeService = verificationCodeService;
    }

    public async Task<bool> Handle(VerifyResetCodeCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        if (user == null)
        {
            throw new InvalidOperationException("Không tìm thấy tài khoản.");
        }

        var isValid = await _verificationCodeService.ValidateCodeAsync(
            $"reset:{user.Email}",
            request.Code.Trim(),
            cancellationToken);

        if (!isValid)
        {
            throw new InvalidOperationException("Mã xác thực không hợp lệ hoặc đã hết hạn.");
        }

        return true;
    }
}
