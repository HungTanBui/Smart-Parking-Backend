using FluentValidation;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Features.ParkingLots.Common;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;

public class ChangeParkingLotStatusCommandValidator : AbstractValidator<ChangeParkingLotStatusCommand>
{
    public const int ReasonMaxLength = 500;

    public ChangeParkingLotStatusCommandValidator()
    {
        RuleFor(x => x.Status)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(ParkingLotMessages.StatusRequired)
            .Must(v => ParkingLotFieldParser.TryParseStatus(v, out _)).WithMessage(ParkingLotMessages.StatusInvalid);

        RuleFor(x => x.Reason)
            .Must(v => v == null || v.Trim().Length <= ReasonMaxLength)
            .WithMessage(ParkingLotMessages.ReasonTooLong);
    }
}
