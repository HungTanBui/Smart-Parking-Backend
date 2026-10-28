using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

/// <summary>
/// Validator for <see cref="UpdateProfileCommand"/> ensuring profile fields and email domain rules are valid.
/// </summary>
public partial class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    private const int MaxAvatarSizeInBytes = 5 * 1024 * 1024; // 5 MB

    [GeneratedRegex(@"^[a-zA-Z0-9._%+-]+@(gmail\.com|googlemail\.com|outlook\.com|hotmail\.com|live\.com|msn\.com)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex GoogleOrMicrosoftEmailRegex();

    /// <summary>
    /// Initializes validation rules for updating a user profile.
    /// </summary>
    public UpdateProfileCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("User ID is required.");

        When(x => !string.IsNullOrEmpty(x.FullName), () =>
        {
            RuleFor(x => x.FullName)
                .MinimumLength(2).WithMessage("Full name must be at least 2 characters.")
                .MaximumLength(200).WithMessage(AuthMessages.FullNameMaxLength);
        });

        When(x => !string.IsNullOrEmpty(x.PhoneNumber), () =>
        {
            RuleFor(x => x.PhoneNumber)
                .Matches(@"^[0-9+]{8,15}$")
                .WithMessage("Phone number must contain between 8 and 15 digits.");
        });

        When(x => x.AvatarData != null && x.AvatarData.Length > 0, () =>
        {
            RuleFor(x => x.AvatarData!.Length)
                .LessThanOrEqualTo(MaxAvatarSizeInBytes)
                .WithMessage("Avatar image size must not exceed 5 MB.");
        });

        When(x => !string.IsNullOrEmpty(x.Email), () =>
        {
            RuleFor(x => x.Email!)
                .Cascade(CascadeMode.Stop)
                .EmailAddress().WithMessage("Email format is invalid.")
                .MaximumLength(256).WithMessage("Email cannot exceed 256 characters.")
                .Must(BeGoogleOrMicrosoftEmail)
                .WithMessage(AuthMessages.EmailDomainNotSupported);
        });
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
