using SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetFacilityInfoHandlerTests
{
    private readonly Mock<IParkingLotRepository> _lotRepositoryMock;
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly GetFacilityInfoHandler _handler;

    public GetFacilityInfoHandlerTests()
    {
        _lotRepositoryMock = new Mock<IParkingLotRepository>();
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _handler = new GetFacilityInfoHandler(_lotRepositoryMock.Object, _slotRepositoryMock.Object);
    }

    /// <summary>Verifies the default lot reports totals and counts for each floor.</summary>
    /// <returns>A task that completes after verifying the summary.</returns>
    [Fact]
    public async Task Handle_WhenNoParkingLotExists_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        _lotRepositoryMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot>());

        var query = new GetFacilityInfoQuery();

        // Act
        var act = () => _handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>()
            .WithMessage("*Không tìm thấy thông tin bãi đỗ xe*");
    }

    [Fact]
    public async Task Handle_WhenParkingLotExists_ShouldCalculateCountsAndFloorSummariesAccurately()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-01", "Central Parking", "123 Lê Lợi", totalFloors: 2);
        var floor1 = ParkingFloor.Create(lot.Id, 1, "Tầng 1", "T1", "A", 0f);
        var floor2 = ParkingFloor.Create(lot.Id, 2, "Tầng 2", "T2", "B", 3.8f);
        lot.Floors.Add(floor1);
        lot.Floors.Add(floor2);

        var floorCounts = new List<FloorSlotCounts>
        {
            // Floor 1: 1 Available, 1 Occupied
            new(lot.Id, floor1.Id, Total: 2, Available: 1, Reserved: 0, Occupied: 1, Maintenance: 0),
            // Floor 2: 1 Available, 1 Reserved, 1 Maintenance
            new(lot.Id, floor2.Id, Total: 3, Available: 1, Reserved: 1, Occupied: 0, Maintenance: 1)
        };

        _lotRepositoryMock
            .Setup(r => r.GetFacilitySummaryAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByFloorsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(lot.Id)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(floorCounts);

        var query = new GetFacilityInfoQuery();

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(lot.Id);
        result.Code.Should().Be("LOT-01");
        result.Name.Should().Be("Central Parking");
        result.TotalFloors.Should().Be(2);

        // Slot counts
        result.TotalCapacity.Should().Be(5);
        result.AvailableSlots.Should().Be(2);
        result.OccupiedSlots.Should().Be(1);
        result.ReservedSlots.Should().Be(1);
        result.MaintenanceSlots.Should().Be(1);

        // Floor summaries
        result.Floors.Should().HaveCount(2);

        var f1Summary = result.Floors.First(f => f.FloorNumber == 1);
        f1Summary.Name.Should().Be("Tầng 1");
        f1Summary.TotalSlots.Should().Be(2);
        f1Summary.AvailableSlots.Should().Be(1);

        var f2Summary = result.Floors.First(f => f.FloorNumber == 2);
        f2Summary.Name.Should().Be("Tầng 2");
        f2Summary.TotalSlots.Should().Be(3);
        f2Summary.AvailableSlots.Should().Be(1);

        _slotRepositoryMock.Verify(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()), Times.Never);
        _slotRepositoryMock.Verify(r => r.GetSlotsOfLotAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Verifies an empty facility uses its configured capacity.</summary>
    /// <returns>A task that completes after verifying the fallback capacity.</returns>
    [Fact]
    public async Task Handle_WhenSlotsAreEmpty_ShouldUseConfiguredCapacity()
    {
        var lot = ParkingLot.Create("LOT-EMPTY", "Empty Parking", "District 1", totalFloors: 1);
        lot.UpdateCapacity(100);

        _lotRepositoryMock
            .Setup(r => r.GetFacilitySummaryAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByFloorsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<FloorSlotCounts>());

        var result = await _handler.Handle(new GetFacilityInfoQuery(), CancellationToken.None);

        result.Should().NotBeNull();
        result.TotalCapacity.Should().Be(100);
        result.AvailableSlots.Should().Be(0);
        result.Floors.Should().BeEmpty();
    }

    /// <summary>Verifies a legacy lot code still resolves to the seeded lot.</summary>
    /// <returns>A task that completes after verifying the resolved lot.</returns>
    [Fact]
    public async Task Handle_WhenLegacyCodeIsUsed_ShouldSummarizeTheSeededLot()
    {
        var lot = ParkingLot.Create("bai-xe-nguyen-hue", "Central Parking", "District 1", totalFloors: 1);
        _lotRepositoryMock
            .Setup(r => r.GetFacilitySummaryAsync("bai-xe-nguyen-hue", It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByFloorsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(lot.Id)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<FloorSlotCounts>());

        var result = await _handler.Handle(new GetFacilityInfoQuery(" CENTRAL "), CancellationToken.None);

        result.Id.Should().Be(lot.Id);
        _slotRepositoryMock.Verify(
            r => r.GetStatusCountsByFloorsAsync(It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(lot.Id)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies batch handler fetches lots and counts once, preserves request order, resolves legacy aliases, and skips missing lots.
    /// </summary>
    /// <returns>A task that completes after verifying batch facility aggregation.</returns>
    [Fact]
    public async Task BatchHandler_ShouldReturnAggregatedLotsInRequestedOrderAndSkipUnknown()
    {
        var lotA = ParkingLot.Create("bai-xe-nguyen-hue", "Bãi A", "Q10", totalFloors: 1);
        var lotAFloor = ParkingFloor.Create(lotA.Id, 0, "Tầng G", "TG", "A", 0f);
        lotA.Floors.Add(lotAFloor);

        var lotB = ParkingLot.Create("lot-outdoor", "Bãi B", "Q3", totalFloors: 1);
        var lotBFloor = ParkingFloor.Create(lotB.Id, 0, "Tầng G", "TG", "B", 0f);
        lotB.Floors.Add(lotBFloor);

        _lotRepositoryMock
            .Setup(r => r.GetFacilitySummariesAsync(
                It.Is<IReadOnlyCollection<string>>(ids =>
                    ids.SequenceEqual(new[] { "lot-outdoor", "bai-xe-nguyen-hue", "missing-lot" })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { lotA, lotB });

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByFloorsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new FloorSlotCounts(lotA.Id, lotAFloor.Id, Total: 10, Available: 4, Reserved: 2, Occupied: 4, Maintenance: 0),
                new FloorSlotCounts(lotB.Id, lotBFloor.Id, Total: 20, Available: 15, Reserved: 1, Occupied: 3, Maintenance: 1)
            });

        var batchHandler = new GetBatchFacilityInfoHandler(_lotRepositoryMock.Object, _slotRepositoryMock.Object);
        var result = await batchHandler.Handle(
            new GetBatchFacilityInfoQuery(new[] { " lot-outdoor ", "lot-central", "CENTRAL", "missing-lot" }),
            CancellationToken.None);

        result.Should().HaveCount(2);
        result[0].Code.Should().Be("lot-outdoor");
        result[0].AvailableSlots.Should().Be(15);
        result[0].MaintenanceSlots.Should().Be(1);
        result[1].Code.Should().Be("bai-xe-nguyen-hue");
        result[1].AvailableSlots.Should().Be(4);
        result[1].TotalCapacity.Should().Be(10);

        _lotRepositoryMock.Verify(
            r => r.GetFacilitySummariesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _slotRepositoryMock.Verify(
            r => r.GetStatusCountsByFloorsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that when the default facility lookup returns an inactive lot, the handler throws <see cref="KeyNotFoundException"/>.
    /// </summary>
    /// <returns>A task that completes after verifying the rejection.</returns>
    [Fact]
    public async Task Handle_WhenDefaultLotIsInactive_ShouldThrowKeyNotFoundException()
    {
        var inactiveLot = ParkingLot.Create("LOT-INACTIVE", "Inactive Lot", "Addr");
        inactiveLot.Deactivate(Guid.NewGuid());
        _lotRepositoryMock
            .Setup(r => r.GetFacilitySummaryAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inactiveLot);

        var act = () => _handler.Handle(new GetFacilityInfoQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }
}
