using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;

public class VerifyEmailHandler : IRequestHandler<VerifyEmailCommand, bool>
{
    private readonly IUserRepository _userRepository;

    public VerifyEmailHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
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

        var isVerified = user.VerifyEmail(request.Code.Trim());
        if (!isVerified)
        {
            throw new InvalidOperationException(AuthMessages.VerificationCodeInvalidOrExpired);
        }

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return true;
    }
}
