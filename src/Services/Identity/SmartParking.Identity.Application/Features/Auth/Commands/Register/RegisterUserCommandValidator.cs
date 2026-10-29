using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

public partial class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
{
    [GeneratedRegex(@"^[a-zA-Z0-9._%+-]+@(gmail\.com|googlemail\.com|outlook\.com|hotmail\.com|live\.com|msn\.com)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex GoogleOrMicrosoftEmailRegex();

    [GeneratedRegex(@"[A-Z]", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex UppercaseRegex();

    [GeneratedRegex(@"[a-z]", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex LowercaseRegex();

    [GeneratedRegex(@"[0-9]", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex DigitRegex();

    [GeneratedRegex(@"[^a-zA-Z0-9]", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SpecialCharRegex();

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
            .Matches(UppercaseRegex()).WithMessage(AuthMessages.PasswordRequiresUppercase)
            .Matches(LowercaseRegex()).WithMessage(AuthMessages.PasswordRequiresLowercase)
            .Matches(DigitRegex()).WithMessage(AuthMessages.PasswordRequiresDigit)
            .Matches(SpecialCharRegex()).WithMessage(AuthMessages.PasswordRequiresSpecial);

        RuleFor(x => x.ConfirmPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.ConfirmPasswordRequired)
            .Equal(x => x.Password).WithMessage(AuthMessages.ConfirmPasswordMismatch);
    }

    private static bool BeGoogleOrMicrosoftEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        return GoogleOrMicrosoftEmailRegex().IsMatch(email.Trim());
    }
}
