using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Tests.Application.Queries;

/// <summary>
/// Unit tests for <see cref="GetParkingLotByIdHandler"/> using the AAA (Arrange-Act-Assert) pattern.
/// </summary>
public class GetParkingLotByIdHandlerTests
{
    private readonly Mock<IParkingLotRepository> _lotRepositoryMock;
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly Mock<ILotPricingRepository> _pricingRepositoryMock;
    private readonly GetParkingLotByIdHandler _handler;

    public GetParkingLotByIdHandlerTests()
    {
        _lotRepositoryMock = new Mock<IParkingLotRepository>();
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _pricingRepositoryMock = new Mock<ILotPricingRepository>();

        _handler = new GetParkingLotByIdHandler(
            _lotRepositoryMock.Object,
            _slotRepositoryMock.Object,
            _pricingRepositoryMock.Object);
    }

    [Fact]
    public async Task Handle_WhenLotDoesNotExist_ShouldThrowNotFoundException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var query = new GetParkingLotByIdQuery(lotId, CallerIsAdmin: false);

        _lotRepositoryMock
            .Setup(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        // Act
        Func<Task> act = async () => await _handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Không tìm thấy*");

        _lotRepositoryMock.Verify(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>()), Times.Once);
        _slotRepositoryMock.Verify(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenLotIsInactiveAndCallerIsNotAdmin_ShouldThrowNotFoundException()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-01", "Bãi xe A", "123 Đường B");
        lot.Deactivate(Guid.NewGuid());

        var query = new GetParkingLotByIdQuery(lot.Id, CallerIsAdmin: false);

        _lotRepositoryMock
            .Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        // Act
        Func<Task> act = async () => await _handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Không tìm thấy*");

        _lotRepositoryMock.Verify(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenLotIsInactiveAndCallerIsAdmin_ShouldReturnLotDtoSuccessfully()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-INACTIVE", "Bãi xe tạm dừng", "456 Đường C");
        lot.Deactivate(Guid.NewGuid());

        var query = new GetParkingLotByIdQuery(lot.Id, CallerIsAdmin: true);
        var counts = new Dictionary<Guid, LotSlotCounts>
        {
            [lot.Id] = new LotSlotCounts(Total: 50, Available: 20, Occupied: 25, Reserved: 5, Maintenance: 0)
        };

        _lotRepositoryMock
            .Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(counts);

        _pricingRepositoryMock
            .Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        _slotRepositoryMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(lot.Id);
        result.Name.Should().Be("Bãi xe tạm dừng");
        result.IsActive.Should().BeFalse();
        result.Slots.Total.Should().Be(50);
        result.Slots.Available.Should().Be(20);
        result.Slots.Occupied.Should().Be(25);
        result.HasEvCharging.Should().BeFalse();

        _lotRepositoryMock.Verify(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenLotHasEvChargingAmenity_ShouldSetHasEvChargingToTrue()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-EV-AMENITY", "Bãi xe có trạm sạc", "789 Đường D");
        lot.UpdateAmenities(LotAmenities.EvCharging | LotAmenities.Camera);

        var query = new GetParkingLotByIdQuery(lot.Id, CallerIsAdmin: false);

        _lotRepositoryMock
            .Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        _pricingRepositoryMock
            .Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        _slotRepositoryMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.HasEvCharging.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenLotHasEvSlotsInSlotRepository_ShouldSetHasEvChargingToTrue()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-EV-SLOTS", "Bãi xe ô tô điện", "101 Đường E");
        lot.UpdateAmenities(LotAmenities.Camera);

        var query = new GetParkingLotByIdQuery(lot.Id, CallerIsAdmin: false);

        _lotRepositoryMock
            .Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        _pricingRepositoryMock
            .Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        _slotRepositoryMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { lot.Id });

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.HasEvCharging.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenPricingPolicyExists_ShouldMapHourlyPriceToDto()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-PRICE", "Bãi xe tính phí", "202 Đường F");
        var query = new GetParkingLotByIdQuery(lot.Id, CallerIsAdmin: false);

        var terms = PricingTerms.Default with { HourlyPrice = 15000 };
        var pricingPolicy = LotPricingPolicy.Create(lot.Id, 1, DateTime.UtcNow.AddDays(-10), Guid.NewGuid(), terms);

        _lotRepositoryMock
            .Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        _slotRepositoryMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        _pricingRepositoryMock
            .Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pricingPolicy);

        _slotRepositoryMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.HourlyPrice.Should().Be(15000);
    }
}
