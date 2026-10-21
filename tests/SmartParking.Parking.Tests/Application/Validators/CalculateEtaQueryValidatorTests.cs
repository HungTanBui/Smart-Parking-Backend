using FluentValidation.TestHelper;
using SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

namespace SmartParking.Parking.Tests.Application.Validators;

public class CalculateEtaQueryValidatorTests
{
    private readonly CalculateEtaQueryValidator _validator = new();

    [Fact]
    public void Validate_WhenAllCoordinatesValid_ShouldNotHaveErrors()
    {
        var query = new CalculateEtaQuery(10.7626, 106.6602, 10.7743, 106.7032, "driving");
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_WhenOriginAndDestCoordinatesOutOfRange_ShouldHaveErrors()
    {
        var query = new CalculateEtaQuery(-95.0, 190.0, 95.0, -190.0, "flying");
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OriginLatitude);
        result.ShouldHaveValidationErrorFor(x => x.OriginLongitude);
        result.ShouldHaveValidationErrorFor(x => x.DestinationLatitude);
        result.ShouldHaveValidationErrorFor(x => x.DestinationLongitude);
        result.ShouldHaveValidationErrorFor(x => x.Mode);
    }
}
