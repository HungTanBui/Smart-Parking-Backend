using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;

/// <summary>
/// Validator for <see cref="CreateUserCommand"/> ensuring email domain and password rules are synchronized with registration and login.
/// </summary>
public partial class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "manager", "staff", "user"
    };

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

    /// <summary>
    /// Initializes validation rules for creating a user by an administrator.
    /// </summary>
    public CreateUserCommandValidator()
    {
        RuleFor(x => x.FullName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.FullNameRequired)
            .MaximumLength(200).WithMessage(AuthMessages.FullNameMaxLength);

        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.EmailRequired)
            .EmailAddress().WithMessage(AuthMessages.EmailInvalidFormat)
            .Must(BeGoogleOrMicrosoftEmail)
            .WithMessage(AuthMessages.EmailDomainNotSupported);

        // A shared default password would let anyone who knows it sign in to every quickly created account
        RuleFor(x => x.Password)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.PasswordRequired)
            .MinimumLength(8).WithMessage(AuthMessages.PasswordMinLength)
            .Matches(UppercaseRegex()).WithMessage(AuthMessages.PasswordRequiresUppercase)
            .Matches(LowercaseRegex()).WithMessage(AuthMessages.PasswordRequiresLowercase)
            .Matches(DigitRegex()).WithMessage(AuthMessages.PasswordRequiresDigit)
            .Matches(SpecialCharRegex()).WithMessage(AuthMessages.PasswordRequiresSpecial);

        RuleFor(x => x.Role)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AdminUserMessages.RoleRequired)
            .Must(role => AllowedRoles.Contains(role))
            .WithMessage(AdminUserMessages.RoleInvalid);
    }

    /// <summary>
    /// Checks whether the email belongs to supported Google Gmail or Microsoft Outlook domains.
    /// </summary>
    /// <param name="email">The email address to validate.</param>
    /// <returns>True if the email domain is supported; otherwise, false.</returns>
    private static bool BeGoogleOrMicrosoftEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        return GoogleOrMicrosoftEmailRegex().IsMatch(email.Trim());
    }
}
