using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

public class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    private const int MaxAvatarSizeInBytes = 5 * 1024 * 1024; // 5 MB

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
            RuleFor(x => x.Email)
                .EmailAddress().WithMessage("Email format is invalid.")
                .MaximumLength(256).WithMessage("Email cannot exceed 256 characters.");
        });
    }
}
