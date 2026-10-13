using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetAllSlotsHandlerTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly GetAllSlotsHandler _handler;

    public GetAllSlotsHandlerTests()
    {
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _handler = new GetAllSlotsHandler(_slotRepositoryMock.Object);
    }

    [Fact]
    public async Task Handle_WithoutFloorNumber_ShouldReturnAllSlots()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var slots = new List<ParkingSlot>
        {
            ParkingSlot.Create(lotId, floorId, zoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available),
            ParkingSlot.Create(lotId, floorId, zoneId, "A-02", 2, 2, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied)
        };

        _slotRepositoryMock
            .Setup(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetAllSlotsQuery();

        // Act
        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        // Assert
        result.Should().HaveCount(2);
        result[0].SlotCode.Should().Be("A-01");
        result[0].Status.Should().Be(SlotStatus.Available);
        result[1].SlotCode.Should().Be("A-02");
        result[1].Status.Should().Be(SlotStatus.Occupied);

        _slotRepositoryMock.Verify(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()), Times.Once);
        _slotRepositoryMock.Verify(r => r.GetSlotsByFloorNumberAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithFloorNumber_ShouldReturnSlotsForSpecificFloor()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var floorNumber = 2;

        var slots = new List<ParkingSlot>
        {
            ParkingSlot.Create(lotId, floorId, zoneId, "B-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available)
        };

        _slotRepositoryMock
            .Setup(r => r.GetSlotsByFloorNumberAsync(floorNumber, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetAllSlotsQuery(floorNumber);

        // Act
        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        // Assert
        result.Should().HaveCount(1);
        result[0].SlotCode.Should().Be("B-01");

        _slotRepositoryMock.Verify(r => r.GetSlotsByFloorNumberAsync(floorNumber, It.IsAny<CancellationToken>()), Times.Once);
        _slotRepositoryMock.Verify(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
