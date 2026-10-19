using FluentValidation;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Validation;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;

public class AddVehicleCommandValidator : AbstractValidator<AddVehicleCommand>
{
    public AddVehicleCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(VehicleMessages.Unauthenticated);

        RuleFor(x => x.LicensePlate).ValidLicensePlate();
        RuleFor(x => x.VehicleType).SupportedVehicleType();
        RuleFor(x => x.EngineType).ValidEngineType();
        RuleFor(x => x.VehicleBrand).OptionalMaxLength(50, VehicleMessages.BrandMaxLength);
        RuleFor(x => x.VehicleModel).OptionalMaxLength(50, VehicleMessages.ModelMaxLength);
        RuleFor(x => x.CustomName).OptionalMaxLength(100, VehicleMessages.CustomNameMaxLength);
        RuleFor(x => x.VehicleColor).OptionalMaxLength(50, VehicleMessages.ColorMaxLength);
    }
}
