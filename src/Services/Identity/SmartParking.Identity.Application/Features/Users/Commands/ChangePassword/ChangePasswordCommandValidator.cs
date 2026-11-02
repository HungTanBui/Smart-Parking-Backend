using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;

public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(UserMessages.UserIdRequired);

        RuleFor(x => x.OldPassword)
            .NotEmpty()
            .WithMessage(UserMessages.CurrentPasswordRequired);

        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(AuthMessages.PasswordRequired)
            .MinimumLength(8).WithMessage(AuthMessages.PasswordMinLength)
            .Matches(@"[A-Z]").WithMessage(AuthMessages.PasswordRequiresUppercase)
            .Matches(@"[0-9]").WithMessage(AuthMessages.PasswordRequiresDigit)
            .Matches(@"[^a-zA-Z0-9]").WithMessage(AuthMessages.PasswordRequiresSpecial)
            .NotEqual(x => x.OldPassword).WithMessage(UserMessages.NewPasswordCannotBeSame);
    }
}
