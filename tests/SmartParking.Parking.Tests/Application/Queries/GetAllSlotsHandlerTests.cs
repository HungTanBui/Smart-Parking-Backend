using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Security;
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
    private readonly Mock<IStaffAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly GetAllSlotsHandler _handler;

    public GetAllSlotsHandlerTests()
    {
        _handler = new GetAllSlotsHandler(
            _slotRepositoryMock.Object,
            _lotRepositoryMock.Object,
            new LotAccess(_lotRepositoryMock.Object, _assignmentRepositoryMock.Object));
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

        _lotRepositoryMock
            .Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingLot.Create("LOT-GUID", "Bãi xe Guid", "Địa chỉ", 10));
        _slotRepositoryMock
            .Setup(r => r.GetSlotsOfLotAsync(It.IsAny<Guid>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var query = new GetAllSlotsQuery(FloorNumber: null, LotId: lotId.ToString());

        var result = (await _handler.Handle(query, CancellationToken.None)).ToList();

        result.Should().HaveCount(1);
        result[0].SlotCode.Should().Be("L-01");
        _lotRepositoryMock.Verify(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()), Times.Once);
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

    [Theory]
    [InlineData("lot-central", 3)]
    [InlineData("central", null)]
    [InlineData("unknown-code", null)]
    public async Task Handle_WithAnUnknownLotCode_ThrowsNotFound_InsteadOfReturningAnotherLotsSlots(string lotId, int? floor)
    {
        // M27: the hard-coded "lot-central" alias and the fall-back to every lot's slots are gone
        _lotRepositoryMock
            .Setup(r => r.GetByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var act = () => _handler.Handle(new GetAllSlotsQuery(FloorNumber: floor, LotId: lotId), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
        _slotRepositoryMock.Verify(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>()), Times.Never);
        _slotRepositoryMock.Verify(r => r.GetSlotsByFloorNumberAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithAnUnknownLotGuid_ThrowsNotFound()
    {
        _lotRepositoryMock
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var act = () => _handler.Handle(new GetAllSlotsQuery(FloorNumber: null, LotId: Guid.NewGuid().ToString()), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_ShowsThePlate_OnlyToACallerWhoMayOperateTheLot()
    {
        var lot = ParkingLot.Create("LOT-PLATE", "Bãi xe", "Địa chỉ", 10);
        var slot = ParkingSlot.Create(lot.Id, Guid.NewGuid(), Guid.NewGuid(), "P-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        slot.MarkAsOccupied("51K-777.66");
        _slotRepositoryMock.Setup(r => r.GetAllSlotsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([slot]);
        var manager = Guid.NewGuid();
        _lotRepositoryMock.Setup(r => r.IsManagedByAsync(lot.Id, manager, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _assignmentRepositoryMock
            .Setup(r => r.GetActiveAssignmentsByStaffIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var anonymous = (await _handler.Handle(new GetAllSlotsQuery(), CancellationToken.None)).Single();
        var owner = (await _handler.Handle(new GetAllSlotsQuery(Caller: new LotCaller(manager, false, true, false)), CancellationToken.None)).Single();
        var otherStaff = (await _handler.Handle(new GetAllSlotsQuery(Caller: new LotCaller(Guid.NewGuid(), false, false, true)), CancellationToken.None)).Single();

        anonymous.CurrentPlateNumber.Should().BeNull();
        anonymous.ParkingLotId.Should().Be(lot.Id);
        owner.CurrentPlateNumber.Should().Be("51K-777.66");
        otherStaff.CurrentPlateNumber.Should().BeNull();
    }
}
