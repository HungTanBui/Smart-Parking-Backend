using FluentValidation;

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
            .NotEmpty().WithMessage("UserId là bắt buộc.");

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("Vai trò mới là bắt buộc.")
            .Must(role => AllowedRoles.Contains(role))
            .WithMessage("Vai trò phải là một trong: admin, manager, staff, user.");
    }
}

