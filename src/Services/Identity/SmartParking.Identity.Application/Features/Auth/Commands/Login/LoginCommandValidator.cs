using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

public partial class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    [GeneratedRegex(@"^[a-zA-Z0-9._%+-]+@(gmail\.com|googlemail\.com|outlook\.com|hotmail\.com|live\.com|msn\.com)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex GoogleOrMicrosoftEmailRegex();

    public LoginCommandValidator()
    {
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.EmailRequired)
            .EmailAddress().WithMessage(AuthMessages.EmailInvalidFormat)
            .Must(BeGoogleOrMicrosoftEmail)
            .WithMessage(AuthMessages.EmailDomainNotSupported);

        RuleFor(x => x.Password)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.PasswordRequired);
    }

    private static bool BeGoogleOrMicrosoftEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        return GoogleOrMicrosoftEmailRegex().IsMatch(email.Trim());
    }
}
