using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.ParkingLots;

/// <summary>Unit tests for lot validation, normalization and mapping (no database).</summary>
public class ParkingLotRulesTests
{
    private static CreateParkingLotCommand ValidCommand() => new(
        AdminId: Guid.NewGuid(),
        Code: null,
        Name: "Bãi xe Bến Thành",
        Address: "1 Lê Lai, Quận 1",
        Description: null,
        Latitude: 10.77m,
        Longitude: 106.69m,
        EntranceLatitude: null,
        EntranceLongitude: null,
        Is24Hours: true,
        OpenTime: null,
        CloseTime: null,
        ContactPhone: null,
        HeightLimitMeters: null,
        IsCovered: false,
        Amenities: null,
        SearchRadiusMeters: null,
        SupportedVehicleTypes: null);

    [Fact]
    public void Validator_AcceptsMinimalValidCommand()
    {
        new CreateParkingLotCommandValidator().Validate(ValidCommand()).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("22:00", "06:00", true)]  // overnight
    [InlineData("06:00", "22:00", true)]
    [InlineData("06:00", "06:00", false)]
    [InlineData("6:00", "22:00", false)]
    [InlineData("06:00", null, false)]
    public void Validator_OpeningHours(string? open, string? close, bool valid)
    {
        var command = ValidCommand() with { Is24Hours = false, OpenTime = open, CloseTime = close };
        new CreateParkingLotCommandValidator().Validate(command).IsValid.Should().Be(valid);
    }

    [Theory]
    [InlineData("bai-xe-1", true)]
    [InlineData("BAI-XE-1", true)] // normalized to lower case
    [InlineData("ab", false)]
    [InlineData("bai--xe", false)]
    [InlineData("-bai", false)]
    [InlineData("bãi-xe", false)]
    public void Validator_Code(string code, bool valid)
    {
        new CreateParkingLotCommandValidator().Validate(ValidCommand() with { Code = code }).IsValid.Should().Be(valid);
    }

    [Theory]
    [InlineData("0901234567", "0901234567")]
    [InlineData("090 123 4567", "0901234567")]
    [InlineData("+84 901-234-567", "0901234567")]
    [InlineData("84901234567", "0901234567")]
    [InlineData("028.3812.3456", "02838123456")]
    [InlineData("0123456789", null)]
    [InlineData("090123456", null)]
    [InlineData("abc", null)]
    public void NormalizePhone(string input, string? expected)
    {
        TextNormalizer.NormalizePhone(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("Bãi Đỗ Xe Đà Nẵng", "bai-do-xe-da-nang")]
    [InlineData("  Bãi xe   Nguyễn Huệ!! ", "bai-xe-nguyen-hue")]
    [InlineData("Ô", "bai-do")]
    public void Slugify(string input, string expected)
    {
        TextNormalizer.Slugify(input).Should().Be(expected);
    }

    [Fact]
    public void Slugify_LimitsLengthTo50()
    {
        TextNormalizer.Slugify(new string('a', 30) + " " + new string('b', 30)).Length.Should().BeLessThanOrEqualTo(50);
    }

    [Fact]
    public void Mapper_NormalizesFields()
    {
        var command = ValidCommand() with
        {
            Name = "  Bãi   A  ",
            Is24Hours = false,
            OpenTime = "22:00",
            CloseTime = "06:00",
            ContactPhone = "+84 28 3812 3456",
            Amenities = ["camera", "EvCharging", "Camera"],
            SupportedVehicleTypes = ["car", "motorbike"]
        };

        var details = ParkingLotInputMapper.ToDetails(command);

        details.Name.Should().Be("Bãi A");
        details.OpenTime.Should().Be(new TimeOnly(22, 0));
        details.CloseTime.Should().Be(new TimeOnly(6, 0));
        details.ContactPhone.Should().Be("02838123456");
        details.Amenities.Should().Be(LotAmenities.Camera | LotAmenities.EvCharging);
        details.SearchRadiusMeters.Should().Be(1000);
        details.SupportedVehicleTypes.Should().Be(SupportedVehicleTypes.Car | SupportedVehicleTypes.Motorbike);
    }

    [Theory]
    [InlineData("Open", true)]
    [InlineData("maintenance", true)]
    [InlineData("2", false)]
    [InlineData("Deleted", false)]
    [InlineData("", false)]
    public void StatusValidator(string status, bool valid)
    {
        new ChangeParkingLotStatusCommandValidator()
            .Validate(new ChangeParkingLotStatusCommand(Guid.NewGuid(), Guid.NewGuid(), status, null))
            .IsValid.Should().Be(valid);
    }

    [Theory]
    [InlineData(1, 50, true)]
    [InlineData(1, 51, false)]
    [InlineData(0, 10, false)]
    public void ListValidator_Paging(int page, int pageSize, bool valid)
    {
        new GetParkingLotsQueryValidator()
            .Validate(new GetParkingLotsQuery(null, null, false, page, pageSize, false))
            .IsValid.Should().Be(valid);
    }

    [Fact]
    public void SlotStats_OccupancyRate()
    {
        var stats = LotSlotStatsDto.From(new LotSlotCounts(Total: 4, Available: 1, Reserved: 1, Occupied: 1, Maintenance: 0, Unavailable: 1));
        stats.OccupancyRate.Should().Be(50.0);
        stats.Unavailable.Should().Be(1);
        LotSlotStatsDto.From(LotSlotCounts.Empty).OccupancyRate.Should().Be(0);
    }

    [Fact]
    public void Domain_ManagedLot_LifeCycle()
    {
        var admin = Guid.NewGuid();
        var lot = ParkingLot.Create("bai-a", ParkingLotInputMapper.ToDetails(ValidCommand() with { Latitude = 10.1234567m }), admin);

        lot.Status.Should().Be(ParkingLotStatus.Open);
        lot.IsActive.Should().BeTrue();
        lot.CreatedBy.Should().Be(admin);
        lot.Latitude.Should().Be(10.123457m, "rounded to 6 decimals");
        lot.UpdatedAt.Should().BeNull();

        lot.ChangeStatus(ParkingLotStatus.Maintenance, "  Bảo trì thang máy ", admin);
        lot.Status.Should().Be(ParkingLotStatus.Maintenance);
        lot.StatusReason.Should().Be("Bảo trì thang máy");
        lot.UpdatedBy.Should().Be(admin);

        lot.Deactivate(admin);
        lot.IsActive.Should().BeFalse();
        lot.Activate(admin);
        lot.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Domain_LegacyCreate_KeepsDefaults()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi A", "1 Đường B");

        lot.Status.Should().Be(ParkingLotStatus.Open);
        lot.IsActive.Should().BeTrue();
        lot.Is24Hours.Should().BeTrue();
        lot.SearchRadiusMeters.Should().Be(1000);
        lot.SupportedVehicleTypes.Should().Be(SupportedVehicleTypes.Car);
    }
}
