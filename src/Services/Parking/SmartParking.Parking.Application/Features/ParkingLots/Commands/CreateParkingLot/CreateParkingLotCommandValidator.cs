using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Application.Features.ParkingLots.Common;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;

public partial class CreateParkingLotCommandValidator : ParkingLotInputValidator<CreateParkingLotCommand>
{
    public CreateParkingLotCommandValidator()
    {
        RuleFor(x => x.Code)
            .Must(code => IsValidCode(code!.Trim().ToLowerInvariant()))
            .When(x => !string.IsNullOrWhiteSpace(x.Code))
            .WithMessage(ParkingLotMessages.CodeInvalid);

        RuleFor(x => x.Status)
            .Must(v => ParkingLotFieldParser.TryParseStatus(v, out _))
            .When(x => !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage(ParkingLotMessages.StatusInvalid);
    }

    public static bool IsValidCode(string code) =>
        code.Length is >= 3 and <= TextNormalizer.MaxCodeLength && CodePattern().IsMatch(code);

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex CodePattern();
}
