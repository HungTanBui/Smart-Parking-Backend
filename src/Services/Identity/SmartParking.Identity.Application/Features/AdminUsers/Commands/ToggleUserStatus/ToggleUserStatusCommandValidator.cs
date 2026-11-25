using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;

public class ToggleUserStatusCommandValidator : AbstractValidator<ToggleUserStatusCommand>
{
    public ToggleUserStatusCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(AdminUserMessages.UserIdRequired);

        RuleFor(x => x.Reason)
            .Must(r => r is { Length: > 0 } && r.Trim().Length is >= 5 and <= 500)
            .WithMessage(AdminUserMessages.ReasonRequired);
    }
}
