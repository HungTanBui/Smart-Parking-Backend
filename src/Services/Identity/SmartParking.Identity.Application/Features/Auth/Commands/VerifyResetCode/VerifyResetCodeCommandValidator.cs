using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;

public partial class VerifyResetCodeCommandValidator : AbstractValidator<VerifyResetCodeCommand>
{
    [GeneratedRegex(@"^[a-zA-Z0-9._%+-]+@(gmail\.com|googlemail\.com|outlook\.com|hotmail\.com|live\.com|msn\.com)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex GoogleOrMicrosoftEmailRegex();

    public VerifyResetCodeCommandValidator()
    {
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.EmailRequired)
            .EmailAddress().WithMessage(AuthMessages.EmailInvalidFormat)
            .Must(BeGoogleOrMicrosoftEmail)
            .WithMessage(AuthMessages.EmailDomainNotSupported);

        RuleFor(x => x.Code)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.VerificationCodeRequired)
            .Length(6).WithMessage(AuthMessages.VerificationCodeExactLength)
            .Matches(@"^[0-9]{6}$").WithMessage(AuthMessages.VerificationCodeNumericOnly);
    }

    private static bool BeGoogleOrMicrosoftEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        return GoogleOrMicrosoftEmailRegex().IsMatch(email.Trim());
    }
}

