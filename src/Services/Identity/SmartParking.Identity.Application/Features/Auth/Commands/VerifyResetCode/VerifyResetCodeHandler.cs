using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;

/// <summary>
/// Handler checking validity of password reset verification codes without consuming them.
/// </summary>
public class VerifyResetCodeHandler : IRequestHandler<VerifyResetCodeCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly IVerificationCodeService _verificationCodeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="VerifyResetCodeHandler"/> class with dependencies.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="verificationCodeService">Service managing verification OTP codes in Redis.</param>
    public VerifyResetCodeHandler(
        IUserRepository userRepository,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _verificationCodeService = verificationCodeService;
    }

    /// <summary>
    /// Handles verifying the reset code's presence and validity in the cache; an unknown email fails like a wrong code.
    /// </summary>
    /// <param name="request">The verify reset code command containing email and code to test.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True indicating the code is currently valid.</returns>
    public async Task<bool> Handle(VerifyResetCodeCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        // Same error as a wrong code, so the endpoint cannot be used to find out which emails are registered
        if (user == null)
        {
            throw new BusinessRuleException(ErrorCodes.VerificationCodeInvalidOrExpired, AuthMessages.VerificationCodeInvalidOrExpired);
        }

        var isValid = await _verificationCodeService.ValidateCodeAsync(
            $"reset:{user.Email}",
            request.Code.Trim(),
            cancellationToken);

        if (!isValid)
        {
            throw new BusinessRuleException(ErrorCodes.VerificationCodeInvalidOrExpired, AuthMessages.VerificationCodeInvalidOrExpired);
        }

        return true;
    }
}
