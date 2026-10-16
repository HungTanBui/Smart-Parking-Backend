using FluentValidation;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

public class EditVehicleCommandValidator : AbstractValidator<EditVehicleCommand>
{
    public EditVehicleCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("User ID is required.");

        RuleFor(x => x.VehicleId)
            .NotEmpty()
            .WithMessage("Mã phương tiện (Vehicle ID) không được để trống.");

        When(x => !string.IsNullOrEmpty(x.CustomName), () =>
        {
            RuleFor(x => x.CustomName)
                .MaximumLength(100)
                .WithMessage("Tên gợi nhớ không được vượt quá 100 ký tự.");
        });

        When(x => !string.IsNullOrEmpty(x.VehicleColor), () =>
        {
            RuleFor(x => x.VehicleColor)
                .MaximumLength(50)
                .WithMessage("Màu xe không được vượt quá 50 ký tự.");
        });
    }
}
