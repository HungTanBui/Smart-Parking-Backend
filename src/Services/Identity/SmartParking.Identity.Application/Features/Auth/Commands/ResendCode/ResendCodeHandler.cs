using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;

public class ResendCodeHandler : IRequestHandler<ResendCodeCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IEmailService _emailService;

    public ResendCodeHandler(IUserRepository userRepository, IEmailService emailService)
    {
        _userRepository = userRepository;
        _emailService = emailService;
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
        user.SetVerificationCode(newCode, DateTime.UtcNow.AddMinutes(15));

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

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
