using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

/// <summary>
/// Validator for <see cref="UpdateProfileCommand"/> ensuring profile fields are valid.
/// Email has no rule here because the handler never changes it.
/// </summary>
public class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    private const int MaxAvatarSizeInBytes = 5 * 1024 * 1024; // 5 MB

    /// <summary>
    /// Initializes validation rules for updating a user profile.
    /// </summary>
    public UpdateProfileCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(UserMessages.UserIdRequired);

        When(x => !string.IsNullOrEmpty(x.FullName), () =>
        {
            RuleFor(x => x.FullName)
                .MinimumLength(2).WithMessage(UserMessages.FullNameMinLength)
                .MaximumLength(200).WithMessage(AuthMessages.FullNameMaxLength);
        });

        When(x => !string.IsNullOrEmpty(x.PhoneNumber), () =>
        {
            RuleFor(x => x.PhoneNumber)
                .Matches(@"^[0-9+]{8,15}$")
                .WithMessage(UserMessages.PhoneNumberInvalid);
        });

        When(x => x.AvatarData != null && x.AvatarData.Length > 0, () =>
        {
            RuleFor(x => x.AvatarData!.Length)
                .LessThanOrEqualTo(MaxAvatarSizeInBytes)
                .WithMessage(UserMessages.AvatarTooLarge);
        });
    }
}
