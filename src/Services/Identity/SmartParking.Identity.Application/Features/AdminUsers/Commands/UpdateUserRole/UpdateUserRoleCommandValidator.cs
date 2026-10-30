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
            .NotEmpty().WithMessage("User ID is required.");

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("New role is required.")
            .Must(role => AllowedRoles.Contains(role))
            .WithMessage("Role must be one of: admin, manager, staff, user.");
    }
}
