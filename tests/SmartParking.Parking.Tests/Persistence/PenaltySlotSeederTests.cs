using Microsoft.Extensions.Logging;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Seed;

namespace SmartParking.Parking.Tests.Persistence;

/// <summary>
/// Unit tests for <see cref="PenaltySlotSeeder"/>.
/// </summary>
public class PenaltySlotSeederTests
{
    /// <summary>
    /// Verifies target penalty slot count matches <c>max(2, ceil(5% of totalSlotCount))</c>.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(10, 2)]
    [InlineData(40, 2)]
    [InlineData(41, 3)]
    [InlineData(60, 3)]
    [InlineData(144, 8)]
    [InlineData(232, 12)]
    [InlineData(272, 14)]
    [InlineData(401, 21)]
    public void ComputeTargetCount_ComputesMaxOfTwoAndCeilFivePercent(int totalSlots, int expected)
    {
        PenaltySlotSeeder.ComputeTargetCount(totalSlots).Should().Be(expected);
    }

    /// <summary>
    /// Verifies seeding skips maintenance floors and marks the last N available slots on the lowest open floor ordered by zone then slot code.
    /// </summary>
    [Fact]
    public void SeedLot_MarksLastNAvailableSlotsOnLowestNonMaintenanceFloorOrderedByZoneThenSlotCode()
    {
        var lot = ParkingLot.Create("LOT-SEED-1", "Lot Seed 1", "Address 1");
        var floor0 = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        floor0.ChangeStatus(FloorStatus.Maintenance, "Maintenance", Guid.NewGuid());
        var floor1 = ParkingFloor.Create(lot.Id, 1, "Floor 1", "F1", "1", 3.8f);
        var floor2 = ParkingFloor.Create(lot.Id, 2, "Floor 2", "F2", "2", 7.6f);

        var zone0A = ParkingZone.Create(lot.Id, floor0.Id, "A", "Zone A");
        var zone1A = ParkingZone.Create(lot.Id, floor1.Id, "A", "Zone A");
        var zone1B = ParkingZone.Create(lot.Id, floor1.Id, "B", "Zone B");
        var zone2A = ParkingZone.Create(lot.Id, floor2.Id, "A", "Zone A");

        var slots = new List<ParkingSlot>
        {
            CreateSlot(lot.Id, floor0, zone0A, "G-A01", 1),
            CreateSlot(lot.Id, floor1, zone1A, "1-A01", 1),
            CreateSlot(lot.Id, floor1, zone1A, "1-A02", 2),
            CreateSlot(lot.Id, floor1, zone1B, "1-B01", 1),
            CreateSlot(lot.Id, floor1, zone1B, "1-B02", 2),
            CreateSlot(lot.Id, floor1, zone1B, "1-B03", 3),
            CreateSlot(lot.Id, floor2, zone2A, "2-A01", 1)
        };

        // 7 total slots -> max(2, ceil(7 * 0.05)) = 2
        var marked = PenaltySlotSeeder.SeedLot(lot, slots);

        marked.Should().Be(2);
        slots.Where(s => s.IsPenaltySlot).Select(s => s.SlotCode).Should().BeEquivalentTo(["1-B02", "1-B03"]);
        slots.First(s => s.SlotCode == "G-A01").IsPenaltySlot.Should().BeFalse();
        slots.First(s => s.SlotCode == "2-A01").IsPenaltySlot.Should().BeFalse();
    }

    /// <summary>
    /// Verifies occupied, reserved, held, maintenance, and unavailable slots are skipped in favor of earlier available slots.
    /// </summary>
    [Fact]
    public void SeedLot_SkipsOccupiedReservedAndHeldSlots()
    {
        var lot = ParkingLot.Create("LOT-SEED-2", "Lot Seed 2", "Address 2");
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A");

        var s1 = CreateSlot(lot.Id, floor, zone, "G-A01", 1, SlotStatus.Available);
        var s2 = CreateSlot(lot.Id, floor, zone, "G-A02", 2, SlotStatus.Available);
        var s3 = CreateSlot(lot.Id, floor, zone, "G-A03", 3, SlotStatus.Maintenance);
        var s4 = CreateSlot(lot.Id, floor, zone, "G-A04", 4, SlotStatus.Reserved);
        var s5 = CreateSlot(lot.Id, floor, zone, "G-A05", 5, SlotStatus.Occupied);
        var s6 = CreateSlot(lot.Id, floor, zone, "G-A06", 6, SlotStatus.Unavailable);

        var marked = PenaltySlotSeeder.SeedLot(lot, [s1, s2, s3, s4, s5, s6]);

        marked.Should().Be(2);
        s1.IsPenaltySlot.Should().BeTrue();
        s2.IsPenaltySlot.Should().BeTrue();
        s3.IsPenaltySlot.Should().BeFalse();
        s4.IsPenaltySlot.Should().BeFalse();
        s5.IsPenaltySlot.Should().BeFalse();
        s6.IsPenaltySlot.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that when fewer than N available slots exist on the lowest open floor, available slots are marked and a warning is logged.
    /// </summary>
    [Fact]
    public void SeedLot_WhenFewerThanNAvailable_MarksAvailableAndLogsWarning()
    {
        var lot = ParkingLot.Create("LOT-SEED-3", "Lot Seed 3", "Address 3");
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A");

        var available = CreateSlot(lot.Id, floor, zone, "G-A01", 1, SlotStatus.Available);
        var occupied1 = CreateSlot(lot.Id, floor, zone, "G-A02", 2, SlotStatus.Occupied);
        var occupied2 = CreateSlot(lot.Id, floor, zone, "G-A03", 3, SlotStatus.Reserved);
        var logger = new Mock<ILogger>();

        var marked = PenaltySlotSeeder.SeedLot(lot, [available, occupied1, occupied2], logger.Object);

        marked.Should().Be(1);
        available.IsPenaltySlot.Should().BeTrue();
        occupied1.IsPenaltySlot.Should().BeFalse();
        occupied2.IsPenaltySlot.Should().BeFalse();

        logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies running the seeder twice on the same lot changes nothing on the second pass.
    /// </summary>
    [Fact]
    public void SeedLot_IsIdempotent_SecondRunChangesNothing()
    {
        var lot = ParkingLot.Create("LOT-SEED-4", "Lot Seed 4", "Address 4");
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A");
        var slots = Enumerable.Range(1, 5)
            .Select(i => CreateSlot(lot.Id, floor, zone, $"G-A{i:D2}", i))
            .ToList();

        var firstRun = PenaltySlotSeeder.SeedLot(lot, slots);
        var markedCodesAfterFirst = slots.Where(s => s.IsPenaltySlot).Select(s => s.SlotCode).ToList();

        var secondRun = PenaltySlotSeeder.SeedLot(lot, slots);
        var markedCodesAfterSecond = slots.Where(s => s.IsPenaltySlot).Select(s => s.SlotCode).ToList();

        firstRun.Should().Be(2);
        secondRun.Should().Be(0);
        markedCodesAfterSecond.Should().Equal(markedCodesAfterFirst);
    }

    /// <summary>
    /// Verifies a lot that already has a penalty zone is left completely untouched.
    /// </summary>
    [Fact]
    public void SeedLot_LotWithExistingPenaltyZone_LeftUntouched()
    {
        var lot = ParkingLot.Create("LOT-SEED-5", "Lot Seed 5", "Address 5");
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var regularZone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A");
        var penaltyZone = ParkingZone.Create(lot.Id, floor.Id, "P", "Zone P", isPenaltyZone: true);

        var regularSlot = CreateSlot(lot.Id, floor, regularZone, "G-A01", 1);
        var penaltyZoneSlot = CreateSlot(lot.Id, floor, penaltyZone, "G-P01", 1);

        var marked = PenaltySlotSeeder.SeedLot(lot, [regularSlot, penaltyZoneSlot]);

        marked.Should().Be(0);
        regularSlot.IsPenaltySlot.Should().BeFalse();
        penaltyZoneSlot.IsPenaltySlot.Should().BeFalse();
        penaltyZoneSlot.IsEffectivePenaltySlot.Should().BeTrue();
    }

    private static ParkingSlot CreateSlot(
        Guid lotId,
        ParkingFloor floor,
        ParkingZone zone,
        string code,
        int number,
        SlotStatus status = SlotStatus.Available)
    {
        var slot = ParkingSlot.Create(lotId, floor.Id, zone.Id, code, number, 0f, 0f, 0f, 0f, status: status);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(slot, floor);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slot, zone);
        return slot;
    }
}
