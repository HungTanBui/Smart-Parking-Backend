using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

public class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
{
    private static readonly Regex GoogleOrMicrosoftEmailRegex = new(
        @"^[a-zA-Z0-9._%+-]+@(gmail\.com|googlemail\.com|outlook\.com|hotmail\.com|live\.com|msn\.com)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public RegisterUserCommandValidator()
    {
        RuleFor(x => x.FullName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.FullNameRequired)
            .MinimumLength(6).WithMessage(AuthMessages.FullNameMinLength)
            .MaximumLength(200).WithMessage(AuthMessages.FullNameMaxLength);

        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.EmailRequired)
            .EmailAddress().WithMessage(AuthMessages.EmailInvalidFormat)
            .Must(BeGoogleOrMicrosoftEmail)
            .WithMessage(AuthMessages.EmailDomainNotSupported);

        RuleFor(x => x.Password)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.PasswordRequired)
            .MinimumLength(8).WithMessage(AuthMessages.PasswordMinLength)
            .Matches(@"[A-Z]").WithMessage(AuthMessages.PasswordRequiresUppercase)
            .Matches(@"[0-9]").WithMessage(AuthMessages.PasswordRequiresDigit)
            .Matches(@"[^a-zA-Z0-9]").WithMessage(AuthMessages.PasswordRequiresSpecial);

        RuleFor(x => x.ConfirmPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.ConfirmPasswordRequired)
            .Equal(x => x.Password).WithMessage(AuthMessages.ConfirmPasswordMismatch);
    }

    private static bool BeGoogleOrMicrosoftEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        return GoogleOrMicrosoftEmailRegex.IsMatch(email.Trim());
    }
}
