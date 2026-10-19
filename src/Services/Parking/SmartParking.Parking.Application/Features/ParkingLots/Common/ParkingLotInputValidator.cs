using FluentValidation;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.Features.ParkingLots.Common;

/// <summary>Rules for the editable lot fields (SRS 3.2.1, 3.7.2, OR-LOT-01, OR-LOT-10).</summary>
public abstract class ParkingLotInputValidator<T> : AbstractValidator<T> where T : IParkingLotInput
{
    public const int NameMaxLength = 150;
    public const int AddressMaxLength = 255;
    public const int DescriptionMaxLength = 1000;
    public const decimal MinHeightLimit = 1.5m;
    public const decimal MaxHeightLimit = 5.0m;
    public const int MinSearchRadius = 100;
    public const int MaxSearchRadius = 10000;

    protected ParkingLotInputValidator()
    {
        RuleFor(x => x.Name)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(ParkingLotMessages.NameRequired)
            .Must(v => TextNormalizer.CollapseSpaces(v)!.Length <= NameMaxLength).WithMessage(ParkingLotMessages.NameTooLong);

        RuleFor(x => x.Address)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(ParkingLotMessages.AddressRequired)
            .Must(v => TextNormalizer.CollapseSpaces(v)!.Length <= AddressMaxLength).WithMessage(ParkingLotMessages.AddressTooLong);

        RuleFor(x => x.Description)
            .Must(v => v == null || v.Trim().Length <= DescriptionMaxLength)
            .WithMessage(ParkingLotMessages.DescriptionTooLong);

        RuleFor(x => x.Latitude)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(ParkingLotMessages.LatitudeRequired)
            .InclusiveBetween(-90m, 90m).WithMessage(ParkingLotMessages.LatitudeInvalid);

        RuleFor(x => x.Longitude)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(ParkingLotMessages.LongitudeRequired)
            .InclusiveBetween(-180m, 180m).WithMessage(ParkingLotMessages.LongitudeInvalid);

        RuleFor(x => x.EntranceLatitude)
            .InclusiveBetween(-90m, 90m).When(x => x.EntranceLatitude.HasValue)
            .WithMessage(ParkingLotMessages.LatitudeInvalid);

        RuleFor(x => x.EntranceLongitude)
            .InclusiveBetween(-180m, 180m).When(x => x.EntranceLongitude.HasValue)
            .WithMessage(ParkingLotMessages.LongitudeInvalid);

        RuleFor(x => x)
            .Must(x => x.EntranceLatitude.HasValue == x.EntranceLongitude.HasValue)
            .WithMessage(ParkingLotMessages.EntranceIncomplete)
            .OverridePropertyName("entranceLatitude");

        When(x => !x.Is24Hours, () =>
        {
            RuleFor(x => x.OpenTime)
                .Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(ParkingLotMessages.OpeningHoursRequired)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(ParkingLotMessages.TimeInvalid);

            RuleFor(x => x.CloseTime)
                .Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(ParkingLotMessages.OpeningHoursRequired)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(ParkingLotMessages.TimeInvalid);

            RuleFor(x => x)
                .Must(x => !(ParkingLotFieldParser.TryParseTime(x.OpenTime, out var open) && ParkingLotFieldParser.TryParseTime(x.CloseTime, out var close) && open == close))
                .WithMessage(ParkingLotMessages.OpenEqualsClose)
                .OverridePropertyName("closeTime");
        });

        RuleFor(x => x.ContactPhone)
            .Must(v => string.IsNullOrWhiteSpace(v) || TextNormalizer.NormalizePhone(v) != null)
            .WithMessage(ParkingLotMessages.PhoneInvalid);

        RuleFor(x => x.HeightLimitMeters)
            .InclusiveBetween(MinHeightLimit, MaxHeightLimit).When(x => x.HeightLimitMeters.HasValue)
            .WithMessage(ParkingLotMessages.HeightLimitInvalid);

        RuleFor(x => x.Amenities)
            .Must(list => list == null || list.All(a => ParkingLotFieldParser.TryParseAmenity(a, out _)))
            .WithMessage(ParkingLotMessages.AmenityInvalid);

        RuleFor(x => x.SearchRadiusMeters)
            .InclusiveBetween(MinSearchRadius, MaxSearchRadius).When(x => x.SearchRadiusMeters.HasValue)
            .WithMessage(ParkingLotMessages.SearchRadiusInvalid);

        RuleFor(x => x.SupportedVehicleTypes)
            .Must(list => list == null || list.All(t => string.Equals(t?.Trim(), nameof(SupportedVehicleTypes.Car), StringComparison.OrdinalIgnoreCase)))
            .WithMessage(ParkingLotMessages.VehicleTypeUnsupported);
    }
}
