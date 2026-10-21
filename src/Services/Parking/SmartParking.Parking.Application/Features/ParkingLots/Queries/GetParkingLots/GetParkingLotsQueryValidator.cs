using FluentValidation;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Features.ParkingLots.Common;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

public class GetParkingLotsQueryValidator : AbstractValidator<GetParkingLotsQuery>
{
    public const int MaxPageSize = 50;
    public const int SearchMaxLength = 100;

    public GetParkingLotsQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage(ParkingLotMessages.PageInvalid);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize).WithMessage(ParkingLotMessages.PageSizeInvalid);

        RuleFor(x => x.Search)
            .Must(v => v == null || v.Trim().Length <= SearchMaxLength)
            .WithMessage(ParkingLotMessages.SearchTooLong);

        RuleFor(x => x.Status)
            .Must(v => ParkingLotFieldParser.TryParseStatus(v, out _))
            .When(x => !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage(ParkingLotMessages.StatusInvalid);
    }
}
