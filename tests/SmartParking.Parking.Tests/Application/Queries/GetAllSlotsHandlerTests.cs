using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetAllSlotsHandlerTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock = new();
    private readonly Mock<IParkingLotRepository> _lotRepositoryMock = new();
    private readonly GetAllSlotsHandler _handler;

    public GetAllSlotsHandlerTests()
    {
        _handler = new GetAllSlotsHandler(_slotRepositoryMock.Object, _lotRepositoryMock.Object);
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

    [Fact]
    public async Task Handle_WithLotGuidString_ShouldCallGetSlotsOfLotAsync()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slots = new List<ParkingSlot>
        {
            ParkingSlot.Create(lotId, floorId, zoneId, "L-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available)
        };

        _slotRepositoryMock
            .Setup(r => r.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetAllSlotsQuery(FloorNumber: null, LotId: lotId.ToString());

        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        result.Should().HaveCount(1);
        result[0].SlotCode.Should().Be("L-01");
        _slotRepositoryMock.Verify(r => r.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithLotCode_ShouldResolveLotAndCallGetSlotsOfLotAsync()
    {
        var lot = ParkingLot.Create("LOT-CODE", "Bãi xe Test", "Địa chỉ", 50);
        var slots = new List<ParkingSlot>
        {
            ParkingSlot.Create(lot.Id, Guid.NewGuid(), Guid.NewGuid(), "C-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available)
        };

        _lotRepositoryMock
            .Setup(r => r.GetByCodeAsync("LOT-CODE", It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepositoryMock
            .Setup(r => r.GetSlotsOfLotAsync(lot.Id, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetAllSlotsQuery(FloorNumber: 1, LotId: "LOT-CODE");

        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        result.Should().HaveCount(1);
        result[0].SlotCode.Should().Be("C-01");
        _slotRepositoryMock.Verify(r => r.GetSlotsOfLotAsync(lot.Id, 1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithCentralAlias_ShouldResolveNguyenHueFallback()
    {
        var fallbackLot = ParkingLot.Create("bai-xe-nguyen-hue", "Bãi xe Nguyễn Huệ", "Nguyễn Huệ", 80);
        var slots = new List<ParkingSlot>
        {
            ParkingSlot.Create(fallbackLot.Id, Guid.NewGuid(), Guid.NewGuid(), "NH-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available)
        };

        _lotRepositoryMock
            .Setup(r => r.GetByCodeAsync("lot-central", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _lotRepositoryMock
            .Setup(r => r.GetByCodeAsync("bai-xe-nguyen-hue", It.IsAny<CancellationToken>()))
            .ReturnsAsync(fallbackLot);
        _slotRepositoryMock
            .Setup(r => r.GetSlotsOfLotAsync(fallbackLot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetAllSlotsQuery(FloorNumber: null, LotId: "lot-central");

        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        result.Should().HaveCount(1);
        result[0].SlotCode.Should().Be("NH-01");
    }

    [Fact]
    public async Task Handle_WithUnresolvedLotIdAndFloor_FallsBackToFloorNumberAsync()
    {
        _lotRepositoryMock
            .Setup(r => r.GetByCodeAsync("unknown-code", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _slotRepositoryMock
            .Setup(r => r.GetSlotsByFloorNumberAsync(3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot>());

        var query = new GetAllSlotsQuery(FloorNumber: 3, LotId: "unknown-code");

        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        result.Should().BeEmpty();
        _slotRepositoryMock.Verify(r => r.GetSlotsByFloorNumberAsync(3, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithUnresolvedLotIdAndNoFloor_FallsBackToGetAllSlotsAsync()
    {
        _lotRepositoryMock
            .Setup(r => r.GetByCodeAsync("unknown-code", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _slotRepositoryMock
            .Setup(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot>());

        var query = new GetAllSlotsQuery(FloorNumber: null, LotId: "unknown-code");

        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        result.Should().BeEmpty();
        _slotRepositoryMock.Verify(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
