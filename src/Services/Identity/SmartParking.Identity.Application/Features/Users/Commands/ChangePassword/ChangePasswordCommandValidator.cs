using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;

public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("User ID is required.");

        RuleFor(x => x.OldPassword)
            .NotEmpty()
            .WithMessage("Current password is required.");

        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.PasswordRequired)
            .MinimumLength(8).WithMessage(AuthMessages.PasswordMinLength)
            .Matches(@"[A-Z]").WithMessage(AuthMessages.PasswordRequiresUppercase)
            .Matches(@"[0-9]").WithMessage(AuthMessages.PasswordRequiresDigit)
            .Matches(@"[^a-zA-Z0-9]").WithMessage(AuthMessages.PasswordRequiresSpecial)
            .NotEqual(x => x.OldPassword).WithMessage("New password cannot be the same as current password.");
    }
}
