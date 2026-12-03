using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;

public class UpdateUserRoleCommandValidator : AbstractValidator<UpdateUserRoleCommand>
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "manager", "staff", "user"
    };

    public UpdateUserRoleCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(AdminUserMessages.UserIdRequired);

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage(AdminUserMessages.RoleRequired)
            .Must(role => AllowedRoles.Contains(role))
            .WithMessage(AdminUserMessages.RoleInvalid);

        RuleFor(x => x.Reason)
            .Must(r => r is { Length: > 0 } && r.Trim().Length is >= 5 and <= 500)
            .WithMessage(AdminUserMessages.ReasonRequired);
    }
}
