using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

public class VneidLoginCommandValidator : AbstractValidator<VneidLoginCommand>
{
    /// <summary>
    /// Defines the rules: code, PKCE verifier, redirect URI and nonce are required without a ticket;
    /// with a ticket, a valid email is required and the mailed code, when sent, must be 6 digits.
    /// </summary>
    public VneidLoginCommandValidator()
    {
        When(x => string.IsNullOrWhiteSpace(x.Ticket), () =>
        {
            RuleFor(x => x.Code).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
            RuleFor(x => x.CodeVerifier).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
            RuleFor(x => x.RedirectUri).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
            RuleFor(x => x.Nonce).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
        }).Otherwise(() =>
        {
            RuleFor(x => x.Email)
                .NotEmpty().WithMessage(AuthMessages.VneidEmailRequired)
                .EmailAddress().WithMessage(AuthMessages.EmailInvalidFormat)
                .MaximumLength(256).WithMessage(UserMessages.EmailMaxLength);
            RuleFor(x => x.EmailCode)
                .Matches("^[0-9]{6}$").WithMessage(AuthMessages.VneidEmailCodeInvalid)
                .When(x => x.EmailCode != null);
        });
    }
}
