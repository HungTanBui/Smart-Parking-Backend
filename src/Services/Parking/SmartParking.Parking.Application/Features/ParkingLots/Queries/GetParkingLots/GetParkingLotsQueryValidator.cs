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

        // Price validation
        RuleFor(x => x.MinPrice)
            .GreaterThanOrEqualTo(0)
            .When(x => x.MinPrice.HasValue)
            .WithMessage(ParkingLotMessages.MinPriceNegative);

        RuleFor(x => x.MaxPrice)
            .GreaterThanOrEqualTo(0)
            .When(x => x.MaxPrice.HasValue)
            .WithMessage(ParkingLotMessages.MaxPriceNegative);

        RuleFor(x => x.MaxPrice)
            .Must((query, maxPrice) => !query.MinPrice.HasValue || !maxPrice.HasValue || maxPrice.Value >= query.MinPrice.Value)
            .WithMessage(ParkingLotMessages.MaxPriceLessThanMin);

        // User coordinates validation
        RuleFor(x => x.UserLatitude)
            .InclusiveBetween(-90, 90)
            .When(x => x.UserLatitude.HasValue)
            .WithMessage(ParkingLotMessages.UserLatitudeInvalid);

        RuleFor(x => x.UserLongitude)
            .InclusiveBetween(-180, 180)
            .When(x => x.UserLongitude.HasValue)
            .WithMessage(ParkingLotMessages.UserLongitudeInvalid);

        RuleFor(x => x.UserLatitude)
            .Must((query, lat) => !query.UserLongitude.HasValue || lat.HasValue)
            .WithMessage(ParkingLotMessages.UserCoordinatesIncomplete);

        RuleFor(x => x.UserLongitude)
            .Must((query, lng) => !query.UserLatitude.HasValue || lng.HasValue)
            .WithMessage(ParkingLotMessages.UserCoordinatesIncomplete);

        // Radius validation
        RuleFor(x => x.RadiusMeters)
            .InclusiveBetween(1, 50000)
            .When(x => x.RadiusMeters.HasValue)
            .WithMessage(ParkingLotMessages.RadiusMetersInvalid);

        RuleFor(x => x.RadiusMeters)
            .Must((query, radius) => !radius.HasValue || (query.UserLatitude.HasValue && query.UserLongitude.HasValue))
            .WithMessage(ParkingLotMessages.UserCoordinatesRequiredForRadius);

        // Sort validation
        RuleFor(x => x.SortBy)
            .Must(v => string.IsNullOrWhiteSpace(v) || IsValidSortBy(v))
            .WithMessage(ParkingLotMessages.SortByInvalid);

        RuleFor(x => x.SortOrder)
            .Must(v => string.IsNullOrWhiteSpace(v) || v.Equals("asc", StringComparison.OrdinalIgnoreCase) || v.Equals("desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage(ParkingLotMessages.SortOrderInvalid);

        RuleFor(x => x.SortBy)
            .Must((query, sortBy) => string.IsNullOrWhiteSpace(sortBy) || !sortBy.Equals("distance", StringComparison.OrdinalIgnoreCase) || (query.UserLatitude.HasValue && query.UserLongitude.HasValue))
            .WithMessage(ParkingLotMessages.UserCoordinatesRequiredForDistanceSort);
    }

    private static bool IsValidSortBy(string sortBy)
    {
        var s = sortBy.Trim().ToLowerInvariant();
        return s is "distance" or "price" or "available" or "availableslots" or "name" or "rating";
    }
}
