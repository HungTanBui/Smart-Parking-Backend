using SmartParking.Parking.Application.Features.Slots.Queries.GetSlotsByFloor;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetSlotsByFloorHandlerTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly GetSlotsByFloorHandler _handler;

    public GetSlotsByFloorHandlerTests()
    {
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _handler = new GetSlotsByFloorHandler(_slotRepositoryMock.Object);
    }

    [Fact]
    public async Task Handle_WhenCalledWithFloorId_ShouldReturnSlotsForThatFloor()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var slots = new List<ParkingSlot>
        {
            ParkingSlot.Create(lotId, floorId, zoneId, "F1-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available),
            ParkingSlot.Create(lotId, floorId, zoneId, "F1-02", 2, 2, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied)
        };

        _slotRepositoryMock
            .Setup(r => r.GetSlotsByFloorAsync(floorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetSlotsByFloorQuery(floorId);

        // Act
        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        // Assert
        result.Should().HaveCount(2);
        result[0].SlotCode.Should().Be("F1-01");
        result[0].FloorId.Should().Be(floorId);
        result[1].SlotCode.Should().Be("F1-02");
        result[1].FloorId.Should().Be(floorId);

        _slotRepositoryMock.Verify(r => r.GetSlotsByFloorAsync(floorId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
