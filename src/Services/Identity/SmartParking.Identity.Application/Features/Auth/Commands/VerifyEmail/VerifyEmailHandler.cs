using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;

public class VerifyEmailHandler : IRequestHandler<VerifyEmailCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IVerificationCodeService _verificationCodeService;

    public VerifyEmailHandler(
        IUserRepository userRepository,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _verificationCodeService = verificationCodeService;
    }

    public async Task<bool> Handle(VerifyEmailCommand request, CancellationToken cancellationToken)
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

        // Validate and consume OTP from Redis
        var isCodeValid = await _verificationCodeService.ValidateAndConsumeCodeAsync(
            user.Email,
            request.Code.Trim(),
            cancellationToken);

        if (!isCodeValid)
        {
            throw new InvalidOperationException(AuthMessages.VerificationCodeInvalidOrExpired);
        }

        user.MarkEmailAsVerified();
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return true;
    }
}
