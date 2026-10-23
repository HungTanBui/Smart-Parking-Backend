using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Application.Features.ParkingStructure.Floors;
using SmartParking.Parking.Application.Features.ParkingStructure.Slots;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.ParkingStructure;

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
    [InlineData("handicap", SlotType.Handicap)]
    [InlineData("SubscriptionOnly", SlotType.SubscriptionOnly)]
    [InlineData("motorbike", SlotType.Motorbike)]
    public void TryParseSlotType_ByName(string value, SlotType expected)
    {
        StructureRules.TryParseSlotType(value, out var type).Should().BeTrue();
        type.Should().Be(expected);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("Truck")]
    [InlineData("")]
    public void TryParseSlotType_RejectsNumbersAndUnknown(string value)
    {
        StructureRules.TryParseSlotType(value, out _).Should().BeFalse();
    }

    [Fact]
    public void SlotType_KeepsNumericValuesReadByThe3DViewer()
    {
        ((byte)SlotType.Standard).Should().Be(0);
        ((byte)SlotType.VIP).Should().Be(1);
        ((byte)SlotType.Handicap).Should().Be(2);
        ((byte)SlotType.EV).Should().Be(3);
        ((byte)SlotType.SubscriptionOnly).Should().Be(4);
        ((byte)SlotType.Motorbike).Should().Be(5);
    }

    [Fact]
    public void SlotStatus_KeepsNumericValuesReadByThe3DViewer()
    {
        ((byte)SlotStatus.Available).Should().Be(0);
        ((byte)SlotStatus.Reserved).Should().Be(1);
        ((byte)SlotStatus.Occupied).Should().Be(2);
        ((byte)SlotStatus.Maintenance).Should().Be(3);
        ((byte)SlotStatus.Unavailable).Should().Be(4);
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
    public void Slot_InUse_And_SoftDelete()
    {
        var slot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", 1, 0, 0, 0, 0);
        slot.IsInUse.Should().BeFalse();
        slot.MarkAsOccupied("51K12345");
        slot.IsInUse.Should().BeTrue();
        slot.MarkAsReserved(Guid.NewGuid(), null, DateTime.UtcNow.AddHours(1));
        slot.IsInUse.Should().BeTrue();

        var admin = Guid.NewGuid();
        slot.MarkAsAvailable();
        slot.Delete(admin);
        slot.IsActive.Should().BeFalse();
        slot.DeletedBy.Should().Be(admin);
        slot.DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public void Lot_RecordStructureChange_UpdatesTotalsAndAudit()
    {
        var lot = ParkingLot.Create("bai", "Bãi", "Địa chỉ");
        var admin = Guid.NewGuid();

        lot.RecordStructureChange(3, 120, admin);

        lot.TotalFloors.Should().Be(3);
        lot.TotalCapacity.Should().Be(120);
        lot.UpdatedBy.Should().Be(admin);
        lot.UpdatedAt.Should().NotBeNull();
    }
}
