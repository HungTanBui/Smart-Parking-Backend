using FluentValidation;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;

public class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "manager", "staff", "user"
    };

    public CreateUserCommandValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Họ và tên là bắt buộc.")
            .MaximumLength(200).WithMessage("Họ và tên không được vượt quá 200 ký tự.");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email là bắt buộc.")
            .EmailAddress().WithMessage("Định dạng email không hợp lệ.");

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("Vai trò là bắt buộc.")
            .Must(role => AllowedRoles.Contains(role))
            .WithMessage("Vai trò phải là một trong: admin, manager, staff, user.");
    }
}

