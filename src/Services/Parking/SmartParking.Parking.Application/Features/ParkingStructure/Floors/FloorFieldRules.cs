using System.Linq.Expressions;
using FluentValidation;
using SmartParking.Parking.Application.Common.Constants;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Floors;

/// <summary>Name / short name / elevation rules shared by create and update.</summary>
internal static class FloorFieldRules
{
    public const int NameMaxLength = 100;
    public const int ShortNameMaxLength = 20;

    public static void Apply<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, string?>> name,
        Expression<Func<T, string?>> shortName,
        Expression<Func<T, float?>> elevation)
    {
        validator.RuleFor(name)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(ParkingStructureMessages.FloorNameRequired)
            .Must(v => v!.Trim().Length <= NameMaxLength).WithMessage(ParkingStructureMessages.FloorNameTooLong);

        validator.RuleFor(shortName)
            .Must(v => v == null || v.Trim().Length <= ShortNameMaxLength)
            .WithMessage(ParkingStructureMessages.ShortNameTooLong);

        validator.RuleFor(elevation)
            .Must(v => v == null || (float.IsFinite(v.Value) && v.Value is >= -100f and <= 1000f))
            .WithMessage(ParkingStructureMessages.ElevationInvalid);
    }
}
