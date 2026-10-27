using FluentValidation;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Application.Common.Validation;

/// <summary>Validation rules shared by vehicle commands.</summary>
public static class VehicleRuleExtensions
{
    private static readonly HashSet<string> SupportedEngineTypes = new(StringComparer.Ordinal)
    {
        EngineTypes.EV, EngineTypes.GasOil, EngineTypes.Hybrid, EngineTypes.Diesel
    };

    public static IRuleBuilderOptions<T, string?> ValidLicensePlate<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(VehicleMessages.PlateRequired)
            .Must(LicensePlate.IsValid).WithMessage(VehicleMessages.PlateInvalid);

    public static IRuleBuilderOptions<T, string?> SupportedVehicleType<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => VehicleTypeParser.TryParseSupported(value, out _))
            .WithMessage(VehicleMessages.VehicleTypeUnsupported);

    /// <summary>Empty = default (gas/oil); otherwise must normalize to a known engine type.</summary>
    public static IRuleBuilderOptions<T, string?> ValidEngineType<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => string.IsNullOrWhiteSpace(value) || SupportedEngineTypes.Contains(EngineTypes.Normalize(value)))
            .WithMessage(VehicleMessages.EngineTypeInvalid);

    public static IRuleBuilderOptions<T, string?> OptionalMaxLength<T>(this IRuleBuilder<T, string?> rule, int max, string message) =>
        rule.Must(value => value == null || value.Trim().Length <= max).WithMessage(message);
}
