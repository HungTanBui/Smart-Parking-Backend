using FluentValidation;
using SmartParking.Vehicle.Application.Helpers;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;

public class AddVehicleCommandValidator : AbstractValidator<AddVehicleCommand>
{
    public AddVehicleCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("User ID is required.");

        RuleFor(x => x.LicensePlate)
            .NotEmpty()
            .WithMessage("Biển số xe không được để trống.")
            .Must(LicensePlateHelper.IsValid)
            .WithMessage("Biển số xe không đúng định dạng quy định hoặc đã tồn tại.");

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
