using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Application.Features.ParkingStructure.Floors;
using SmartParking.Parking.Application.Features.ParkingStructure.Slots;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.ParkingStructure;

/// <summary>
/// Functional unit tests for parking structure business rules and validators.
/// </summary>
public class StructureRulesTests
{
    [Theory]
    [InlineData("G", "A", 1, "G-A01")]
    [InlineData("1", "J", 12, "1-J12")]
    [InlineData("B1", "C2", 105, "B1-C2105")]
    public void SlotCode_FollowsSeedFormat(string prefix, string zone, int number, string expected)
    {
        StructureRules.SlotCode(prefix, zone, number).Should().Be(expected);
    }

    [Fact]
    public void HighestUsedNumber_IgnoresOtherZonesAndOddCodes()
    {
        var codes = new[] { "G-A01", "G-A07", "G-A10", "G-AB03", "G-A", "G-Ax9" };
        StructureRules.HighestUsedNumber(codes, "G-A").Should().Be(10);
        StructureRules.HighestUsedNumber([], "G-A").Should().Be(0);
    }

    [Theory]
    [InlineData(0, "G", "G")]
    [InlineData(3, "3", "F3")]
    [InlineData(-2, "B2", "B2")]
    public void Defaults_LikeSeed(int floorNumber, string prefix, string shortName)
    {
        StructureRules.DefaultSlotPrefix(floorNumber).Should().Be(prefix);
        StructureRules.DefaultShortName(floorNumber).Should().Be(shortName);
    }

    [Theory]
    [InlineData("Standard", SlotType.Standard)]
    [InlineData("ev", SlotType.EV)]
    [InlineData("EV", SlotType.EV)]
    public void TryParseSlotType_ByName(string value, SlotType expected)
    {
        StructureRules.TryParseSlotType(value, out var type).Should().BeTrue();
        type.Should().Be(expected);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("VIP")]
    [InlineData("Handicap")]
    [InlineData("SubscriptionOnly")]
    [InlineData("Truck")]
    [InlineData("Motorbike")]
    [InlineData("")]
    public void TryParseSlotType_RejectsNumbersAndUnknown(string value)
    {
        StructureRules.TryParseSlotType(value, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, null, true)]
    [InlineData(200, 1, true)]
    [InlineData(201, null, false)]
    [InlineData(5, 0, false)]
    [InlineData(5, 1000, false)]
    public void BulkValidator(int count, int? start, bool valid)
    {
        new BulkCreateSlotsCommandValidator()
            .Validate(new BulkCreateSlotsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), count, start, null))
            .IsValid.Should().Be(valid);
    }

    [Theory]
    [InlineData(0, "Tầng G", null, true)]
    [InlineData(-10, "Hầm 10", "B10", true)]
    [InlineData(-11, "x", null, false)]
    [InlineData(1, "", null, false)]
    [InlineData(1, "Tầng 1", "g-1", false)]
    public void CreateFloorValidator(int number, string name, string? prefix, bool valid)
    {
        new CreateFloorCommandValidator()
            .Validate(new CreateFloorCommand(Guid.NewGuid(), Guid.NewGuid(), number, name, null, prefix, null, false))
            .IsValid.Should().Be(valid);
    }

    [Fact]
    public void CreateFloorValidator_FieldRulesEdgeCases()
    {
        var validator = new CreateFloorCommandValidator();

        // Name too long (> 100 chars)
        var longName = new string('A', 101);
        validator.Validate(new CreateFloorCommand(Guid.NewGuid(), Guid.NewGuid(), 1, longName, null, null, null, false))
            .IsValid.Should().BeFalse();

        // ShortName too long (> 20 chars)
        var longShortName = new string('S', 21);
        validator.Validate(new CreateFloorCommand(Guid.NewGuid(), Guid.NewGuid(), 1, "Tầng 1", longShortName, null, null, false))
            .IsValid.Should().BeFalse();

        // Elevation > 1000
        validator.Validate(new CreateFloorCommand(Guid.NewGuid(), Guid.NewGuid(), 1, "Tầng 1", "F1", null, 1001f, false))
            .IsValid.Should().BeFalse();

        // Elevation < -100
        validator.Validate(new CreateFloorCommand(Guid.NewGuid(), Guid.NewGuid(), 1, "Tầng 1", "F1", null, -101f, false))
            .IsValid.Should().BeFalse();

        // Valid elevation
        validator.Validate(new CreateFloorCommand(Guid.NewGuid(), Guid.NewGuid(), 1, "Tầng 1", "F1", null, 15.5f, false))
            .IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("Open", FloorStatus.Open, true)]
    [InlineData("Maintenance", FloorStatus.Maintenance, true)]
    [InlineData("99", FloorStatus.Open, false)]
    [InlineData("", FloorStatus.Open, false)]
    [InlineData("Unknown", FloorStatus.Open, false)]
    public void TryParseFloorStatus_Checks(string value, FloorStatus expected, bool success)
    {
        StructureRules.TryParseFloorStatus(value, out var status).Should().Be(success);
        if (success) status.Should().Be(expected);
    }

    [Theory]
    [InlineData("Available", SlotStatus.Available, true)]
    [InlineData("Occupied", SlotStatus.Occupied, true)]
    [InlineData("Reserved", SlotStatus.Reserved, true)]
    [InlineData("Maintenance", SlotStatus.Maintenance, true)]
    [InlineData("Unavailable", SlotStatus.Unavailable, true)]
    [InlineData("1", SlotStatus.Available, false)]
    [InlineData(null, SlotStatus.Available, false)]
    public void TryParseSlotStatus_Checks(string? value, SlotStatus expected, bool success)
    {
        StructureRules.TryParseSlotStatus(value, out var status).Should().Be(success);
        if (success) status.Should().Be(expected);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("vertical", true)]
    [InlineData("horizontal", true)]
    [InlineData("diagonal", false)]
    public void IsValidOrientation_Checks(string? orientation, bool valid)
    {
        StructureRules.IsValidOrientation(orientation).Should().Be(valid);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0f, true)]
    [InlineData(100f, true)]
    [InlineData(10_001f, false)]
    [InlineData(-10_001f, false)]
    public void IsValidCoordinate_Checks(float? coord, bool valid)
    {
        StructureRules.IsValidCoordinate(coord).Should().Be(valid);
    }

    [Fact]
    public void StructureRules_NotFoundExceptions_HaveCorrectMessage()
    {
        StructureRules.FloorNotFound().Message.Should().NotBeEmpty();
        StructureRules.ZoneNotFound().Message.Should().NotBeEmpty();
        StructureRules.SlotNotFound().Message.Should().NotBeEmpty();
    }
}
