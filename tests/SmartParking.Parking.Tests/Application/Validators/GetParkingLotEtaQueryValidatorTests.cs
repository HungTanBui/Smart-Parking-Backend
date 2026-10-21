using FluentAssertions;
using FluentValidation.TestHelper;
using SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;

namespace SmartParking.Parking.Tests.Application.Validators;

public class GetParkingLotEtaQueryValidatorTests
{
    private readonly GetParkingLotEtaQueryValidator _validator = new();

    [Fact]
    public void Validate_WhenAllFieldsValid_ShouldNotHaveAnyErrors()
    {
        var query = new GetParkingLotEtaQuery(Guid.NewGuid(), 10.7626, 106.6602, "driving");
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_WhenParkingLotIdEmpty_ShouldHaveValidationError()
    {
        var query = new GetParkingLotEtaQuery(Guid.Empty, 10.7626, 106.6602, "driving");
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ParkingLotId);
    }

    [Theory]
    [InlineData(-91.0)]
    [InlineData(91.0)]
    public void Validate_WhenLatitudeOutOfRange_ShouldHaveValidationError(double invalidLat)
    {
        var query = new GetParkingLotEtaQuery(Guid.NewGuid(), invalidLat, 106.6602, "driving");
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OriginLatitude);
    }

    [Theory]
    [InlineData(-181.0)]
    [InlineData(181.0)]
    public void Validate_WhenLongitudeOutOfRange_ShouldHaveValidationError(double invalidLng)
    {
        var query = new GetParkingLotEtaQuery(Guid.NewGuid(), 10.7626, invalidLng, "driving");
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OriginLongitude);
    }

    [Theory]
    [InlineData("submarine")]
    [InlineData("airplane")]
    [InlineData("rocket")]
    public void Validate_WhenModeInvalid_ShouldHaveValidationError(string invalidMode)
    {
        var query = new GetParkingLotEtaQuery(Guid.NewGuid(), 10.7626, 106.6602, invalidMode);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Mode);
    }

    [Theory]
    [InlineData("driving")]
    [InlineData("motorcycle")]
    [InlineData("walking")]
    [InlineData("bicycling")]
    [InlineData("transit")]
    [InlineData(null)]
    [InlineData("")]
    public void Validate_WhenModeAllowedOrEmpty_ShouldNotHaveModeError(string? validMode)
    {
        var query = new GetParkingLotEtaQuery(Guid.NewGuid(), 10.7626, 106.6602, validMode);
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveValidationErrorFor(x => x.Mode);
    }
}
