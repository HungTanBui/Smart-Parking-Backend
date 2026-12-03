using FluentValidation.TestHelper;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

namespace SmartParking.Parking.Tests.Application.Validators;

public class GetParkingLotsQueryValidatorTests
{
    private readonly GetParkingLotsQueryValidator _validator = new();

    [Fact]
    public void Validate_WhenDefaultQuery_ShouldNotHaveAnyErrors()
    {
        var query = new GetParkingLotsQuery();
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_WhenAllFilterFieldsValid_ShouldNotHaveAnyErrors()
    {
        var query = new GetParkingLotsQuery(
            Page: 1,
            PageSize: 10,
            Search: "Bãi",
            Status: "Open",
            IncludeInactive: false,
            CallerIsAdmin: true,
            UserLatitude: 10.7721,
            UserLongitude: 106.6987,
            RadiusMeters: 3000,
            MinPrice: 10000,
            MaxPrice: 50000,
            HasAvailableSlots: true,
            HasEvCharging: true,
            SortBy: "price",
            SortOrder: "asc");

        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_WhenPageInvalid_ShouldHaveValidationError(int page)
    {
        var query = new GetParkingLotsQuery(Page: page);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Page)
            .WithErrorMessage(ParkingLotMessages.PageInvalid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    [InlineData(-5)]
    public void Validate_WhenPageSizeInvalid_ShouldHaveValidationError(int pageSize)
    {
        var query = new GetParkingLotsQuery(PageSize: pageSize);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorMessage(ParkingLotMessages.PageSizeInvalid);
    }

    [Theory]
    [InlineData("UnknownStatus")]
    [InlineData("Invalid")]
    public void Validate_WhenStatusInvalid_ShouldHaveValidationError(string status)
    {
        var query = new GetParkingLotsQuery(Status: status);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorMessage(ParkingLotMessages.StatusInvalid);
    }

    [Fact]
    public void Validate_WhenMinPriceNegative_ShouldHaveValidationError()
    {
        var query = new GetParkingLotsQuery(MinPrice: -1000);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.MinPrice)
            .WithErrorMessage(ParkingLotMessages.MinPriceNegative);
    }

    [Fact]
    public void Validate_WhenMaxPriceNegative_ShouldHaveValidationError()
    {
        var query = new GetParkingLotsQuery(MaxPrice: -5000);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.MaxPrice)
            .WithErrorMessage(ParkingLotMessages.MaxPriceNegative);
    }

    [Fact]
    public void Validate_WhenMaxPriceLessThanMinPrice_ShouldHaveValidationError()
    {
        var query = new GetParkingLotsQuery(MinPrice: 50000, MaxPrice: 20000);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.MaxPrice)
            .WithErrorMessage(ParkingLotMessages.MaxPriceLessThanMin);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    [InlineData(50001)]
    public void Validate_WhenRadiusMetersOutOfRange_ShouldHaveValidationError(int radius)
    {
        var query = new GetParkingLotsQuery(
            UserLatitude: 10.7721,
            UserLongitude: 106.6987,
            RadiusMeters: radius);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.RadiusMeters)
            .WithErrorMessage(ParkingLotMessages.RadiusMetersInvalid);
    }

    [Theory]
    [InlineData(-91.0)]
    [InlineData(91.0)]
    public void Validate_WhenUserLatitudeOutOfRange_ShouldHaveValidationError(double lat)
    {
        var query = new GetParkingLotsQuery(UserLatitude: lat, UserLongitude: 106.6987);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.UserLatitude)
            .WithErrorMessage(ParkingLotMessages.UserLatitudeInvalid);
    }

    [Theory]
    [InlineData(-181.0)]
    [InlineData(181.0)]
    public void Validate_WhenUserLongitudeOutOfRange_ShouldHaveValidationError(double lng)
    {
        var query = new GetParkingLotsQuery(UserLatitude: 10.7721, UserLongitude: lng);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.UserLongitude)
            .WithErrorMessage(ParkingLotMessages.UserLongitudeInvalid);
    }

    [Fact]
    public void Validate_WhenOnlyOneCoordinateProvided_ShouldRequireBoth()
    {
        var queryOnlyLat = new GetParkingLotsQuery(UserLatitude: 10.7721);
        var resultLat = _validator.TestValidate(queryOnlyLat);
        resultLat.ShouldHaveValidationErrorFor(x => x.UserLongitude)
            .WithErrorMessage(ParkingLotMessages.UserCoordinatesIncomplete);

        var queryOnlyLng = new GetParkingLotsQuery(UserLongitude: 106.6987);
        var resultLng = _validator.TestValidate(queryOnlyLng);
        resultLng.ShouldHaveValidationErrorFor(x => x.UserLatitude)
            .WithErrorMessage(ParkingLotMessages.UserCoordinatesIncomplete);
    }

    [Fact]
    public void Validate_WhenRadiusProvidedWithoutCoordinates_ShouldRequireCoordinates()
    {
        var query = new GetParkingLotsQuery(RadiusMeters: 2000);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.RadiusMeters)
            .WithErrorMessage(ParkingLotMessages.UserCoordinatesRequiredForRadius);
    }

    [Theory]
    [InlineData("invalid_field")]
    [InlineData("created_at")]
    [InlineData("123")]
    public void Validate_WhenSortByInvalid_ShouldHaveValidationError(string sortBy)
    {
        var query = new GetParkingLotsQuery(SortBy: sortBy);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.SortBy)
            .WithErrorMessage(ParkingLotMessages.SortByInvalid);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("ascending")]
    [InlineData("descending")]
    public void Validate_WhenSortOrderInvalid_ShouldHaveValidationError(string sortOrder)
    {
        var query = new GetParkingLotsQuery(SortOrder: sortOrder);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.SortOrder)
            .WithErrorMessage(ParkingLotMessages.SortOrderInvalid);
    }

    [Fact]
    public void Validate_WhenSortByDistanceWithoutCoordinates_ShouldRequireCoordinates()
    {
        var query = new GetParkingLotsQuery(SortBy: "distance");
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.SortBy)
            .WithErrorMessage(ParkingLotMessages.UserCoordinatesRequiredForDistanceSort);
    }
}
