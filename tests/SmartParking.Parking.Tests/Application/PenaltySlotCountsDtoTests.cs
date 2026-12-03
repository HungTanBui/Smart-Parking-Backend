using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Repositories;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Unit tests verifying penalty slot count exposure and exclusion from driver-facing availability and totals.
/// </summary>
public class PenaltySlotCountsDtoTests
{
    /// <summary>
    /// Verifies <see cref="ParkingSlotRepository.AggregateLotCounts"/> excludes individual and zone penalty slots
    /// from driver totals and reports accurate penalty and available penalty slot counts.
    /// </summary>
    [Fact]
    public void AggregateLotCounts_ExcludesPenaltySlotsFromDriverTotalsAndExposesPenaltyCounts()
    {
        var lotId = Guid.NewGuid();
        var nowUtc = DateTime.UtcNow;

        var rows = new List<SlotStatusGroupRow>
        {
            new(lotId, Guid.Empty, SlotStatus.Available, FloorStatus.Open, false, false, false, 8),
            new(lotId, Guid.Empty, SlotStatus.Occupied, FloorStatus.Open, false, false, false, 2),
            new(lotId, Guid.Empty, SlotStatus.Available, FloorStatus.Open, false, true, false, 2),
            new(lotId, Guid.Empty, SlotStatus.Occupied, FloorStatus.Open, false, false, true, 1),
            new(lotId, Guid.Empty, SlotStatus.Available, FloorStatus.Maintenance, false, false, true, 1)
        };

        var result = ParkingSlotRepository.AggregateLotCounts(rows, nowUtc);
        var counts = result[lotId];

        counts.Total.Should().Be(10);
        counts.Available.Should().Be(8);
        counts.Occupied.Should().Be(2);
        counts.PenaltySlotCount.Should().Be(4);
        counts.AvailablePenaltySlotCount.Should().Be(2);
    }

    /// <summary>
    /// Verifies <see cref="ParkingLotDto.From"/> surfaces penalty counts and reports 0 driver capacity when a lot has only penalty slots.
    /// </summary>
    [Fact]
    public void ParkingLotDto_From_ExposesPenaltyCountsAndExcludesPenaltySlotsFromCapacity()
    {
        var lot = ParkingLot.Create("LOT-DTO-1", "DTO Lot 1", "Address");
        lot.UpdateCapacity(2);

        var counts = new LotSlotCounts(
            Total: 0,
            Available: 0,
            Reserved: 0,
            Occupied: 0,
            Maintenance: 0,
            Unavailable: 0,
            PenaltySlotCount: 2,
            AvailablePenaltySlotCount: 2);

        var dto = ParkingLotDto.From(lot, counts, includeAudit: true);

        dto.TotalCapacity.Should().Be(0);
        dto.Slots.Total.Should().Be(0);
        dto.Slots.Available.Should().Be(0);
        dto.PenaltySlotCount.Should().Be(2);
        dto.AvailablePenaltySlotCount.Should().Be(2);
    }

    /// <summary>
    /// Verifies driver search/filter (<c>HasAvailableSlots</c>) ignores penalty slots so a lot with only penalty slots available is treated as full.
    /// </summary>
    [Fact]
    public async Task GetParkingLots_HasAvailableSlotsFilterAndSort_ExcludePenaltySlots()
    {
        var fullRegularLot = ParkingLot.Create("LOT-FULL", "Full Regular Lot", "Addr 1");
        var openRegularLot = ParkingLot.Create("LOT-OPEN", "Open Regular Lot", "Addr 2");

        var counts = new Dictionary<Guid, LotSlotCounts>
        {
            [fullRegularLot.Id] = new(10, Available: 0, Reserved: 0, Occupied: 10, Maintenance: 0, Unavailable: 0, PenaltySlotCount: 2, AvailablePenaltySlotCount: 2),
            [openRegularLot.Id] = new(10, Available: 3, Reserved: 0, Occupied: 7, Maintenance: 0, Unavailable: 0, PenaltySlotCount: 2, AvailablePenaltySlotCount: 1)
        };

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { fullRegularLot, openRegularLot });

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(counts);
        slotRepo.Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var pricingRepo = new Mock<ILotPricingRepository>();
        pricingRepo.Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());

        var handler = new GetParkingLotsHandler(lotRepo.Object, slotRepo.Object, pricingRepo.Object);

        var result = await handler.Handle(
            new GetParkingLotsQuery(HasAvailableSlots: true),
            CancellationToken.None);

        result.Items.Should().ContainSingle(x => x.Id == openRegularLot.Id);
        result.Items[0].Slots.Available.Should().Be(3);
        result.Items[0].PenaltySlotCount.Should().Be(2);
        result.Items[0].AvailablePenaltySlotCount.Should().Be(1);
    }

    /// <summary>
    /// Verifies <see cref="GetFacilityInfoHandler.BuildFacilityInfoDto"/> exposes penalty counts and excludes penalty slots from driver totals.
    /// </summary>
    [Fact]
    public void GetFacilityInfo_BuildFacilityInfoDto_ExposesPenaltyCountsAndExcludesFromDriverCounts()
    {
        var lot = ParkingLot.Create("LOT-FAC", "Facility Lot", "Addr");
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        lot.Floors.Add(floor);
        lot.UpdateCapacity(12);

        var floorRows = new List<FloorSlotCounts>
        {
            new(lot.Id, floor.Id, Total: 10, Available: 6, Reserved: 1, Occupied: 3, Maintenance: 0, Unavailable: 0, PenaltySlotCount: 2, AvailablePenaltySlotCount: 1)
        };

        var dto = GetFacilityInfoHandler.BuildFacilityInfoDto(lot, floorRows);

        dto.TotalCapacity.Should().Be(10);
        dto.AvailableSlots.Should().Be(6);
        dto.PenaltySlotCount.Should().Be(2);
        dto.AvailablePenaltySlotCount.Should().Be(1);
        dto.Floors.Should().ContainSingle();
        dto.Floors.First().TotalSlots.Should().Be(10);
        dto.Floors.First().AvailableSlots.Should().Be(6);
    }
}
