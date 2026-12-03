using FluentValidation;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Validation;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

public class EditVehicleCommandValidator : AbstractValidator<EditVehicleCommand>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EditVehicleCommandValidator"/> class and configures validation rules for editing a vehicle.
    /// </summary>
    public EditVehicleCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(VehicleMessages.Unauthenticated);

        RuleFor(x => x.VehicleId)
            .NotEmpty()
            .WithMessage(ErrorCodes.MSG_VEHICLE_NOT_FOUND);

        RuleFor(x => x.LicensePlate).ValidLicensePlate();
        RuleFor(x => x.VehicleType).SupportedVehicleType();
        RuleFor(x => x.EngineType).ValidEngineType();
        RuleFor(x => x.VehicleBrand).OptionalMaxLength(50, VehicleMessages.BrandMaxLength);
        RuleFor(x => x.VehicleModel).OptionalMaxLength(50, VehicleMessages.ModelMaxLength);
        RuleFor(x => x.CustomName).OptionalMaxLength(100, VehicleMessages.CustomNameMaxLength);
        RuleFor(x => x.VehicleColor).OptionalMaxLength(50, VehicleMessages.ColorMaxLength);
    }
}
