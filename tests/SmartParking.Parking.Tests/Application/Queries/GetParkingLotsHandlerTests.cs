using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetParkingLotsHandlerTests
{
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly GetParkingLotsHandler _handler;

    public GetParkingLotsHandlerTests()
    {
        _handler = new GetParkingLotsHandler(
            _lotRepoMock.Object,
            _slotRepoMock.Object,
            _pricingRepoMock.Object);
    }

    private static ParkingLot CreateTestLot(string code, string name, decimal lat = 10.77m, decimal lng = 106.69m, LotAmenities amenities = LotAmenities.None)
    {
        var lot = ParkingLot.Create(code, name, "Địa chỉ", 100);
        lot.UpdateCoordinates(lat, lng);
        if (amenities != LotAmenities.None)
        {
            lot.UpdateAmenities(amenities);
        }
        return lot;
    }

    [Fact]
    public async Task Handle_FastPath_ReturnsPagedLots()
    {
        var lot1 = CreateTestLot("LOT-01", "Bãi xe A");
        var lot2 = CreateTestLot("LOT-02", "Bãi xe B");

        _lotRepoMock
            .Setup(r => r.SearchAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<ParkingLot> { lot1, lot2 }, 2));

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>
            {
                [lot1.Id] = new LotSlotCounts(Total: 60, Available: 50, Reserved: 0, Occupied: 10, Maintenance: 0),
                [lot2.Id] = new LotSlotCounts(Total: 50, Available: 30, Reserved: 0, Occupied: 20, Maintenance: 0)
            });

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var query = new GetParkingLotsQuery(Page: 1, PageSize: 10);

        var result = await _handler.Handle(query, CancellationToken.None);

        result.Should().NotBeNull();
        result.Items.Should().HaveCount(2);
        result.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Handle_AdvancedPath_WithRadiusFilter_FiltersAndCalculatesDistance()
    {
        var closeLot = CreateTestLot("LOT-CLOSE", "Bãi xe Gần", 10.7769m, 106.7009m); // ~100m
        var farLot = CreateTestLot("LOT-FAR", "Bãi xe Xa", 10.8500m, 106.7500m); // ~10km
        var zeroCoordLot = CreateTestLot("LOT-ZERO", "Bãi xe Không tọa độ", 0m, 0m);

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { closeLot, farLot, zeroCoordLot });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());
        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());
        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        // User is at Nguyen Hue (10.7760, 106.7005), radius 1000m
        var query = new GetParkingLotsQuery(
            UserLatitude: 10.7760,
            UserLongitude: 106.7005,
            RadiusMeters: 1000,
            SortBy: "distance");

        var result = await _handler.Handle(query, CancellationToken.None);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("LOT-CLOSE");
        result.Items[0].DistanceMeters.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_AdvancedPath_WithPriceAndAvailableFilters()
    {
        var lot1 = CreateTestLot("LOT-CHEAP", "Bãi xe Giá rẻ");
        var lot2 = CreateTestLot("LOT-EXPENSIVE", "Bãi xe Giá cao");
        var lotNoPrice = CreateTestLot("LOT-NOPRICE", "Bãi xe Chưa giá");

        var policy1 = LotPricingPolicy.Create(lot1.Id, 1, DateTime.UtcNow.AddDays(-1), null, PricingTerms.Default with { HourlyPrice = 10_000 });
        var policy2 = LotPricingPolicy.Create(lot2.Id, 1, DateTime.UtcNow.AddDays(-1), null, PricingTerms.Default with { HourlyPrice = 50_000 });

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lot1, lot2, lotNoPrice });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>
            {
                [lot1.Id] = new LotSlotCounts(Total: 5, Available: 5, Reserved: 0, Occupied: 0, Maintenance: 0),
                [lot2.Id] = new LotSlotCounts(Total: 5, Available: 0, Reserved: 0, Occupied: 5, Maintenance: 0) // No available slots
            });

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>
            {
                [lot1.Id] = policy1,
                [lot2.Id] = policy2
            });

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        // Filter: MaxPrice = 20000, HasAvailableSlots = true
        var query = new GetParkingLotsQuery(
            MaxPrice: 20_000,
            HasAvailableSlots: true,
            SortBy: "price",
            SortOrder: "asc");

        var result = await _handler.Handle(query, CancellationToken.None);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("LOT-CHEAP");
    }

    [Fact]
    public async Task Handle_AdvancedPath_WithEvChargingFilterAndAvailableSortingAscAndDefaultDesc()
    {
        var evLot = CreateTestLot("LOT-EV", "Bãi xe có EV", amenities: LotAmenities.EvCharging);
        var normalLot = CreateTestLot("LOT-NORMAL", "Bãi xe thường");

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { evLot, normalLot });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>
            {
                [evLot.Id] = new LotSlotCounts(Total: 10, Available: 10, Reserved: 0, Occupied: 0, Maintenance: 0),
                [normalLot.Id] = new LotSlotCounts(Total: 20, Available: 20, Reserved: 0, Occupied: 0, Maintenance: 0)
            });

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { evLot.Id });

        // SortBy = "availableslots" with SortOrder = null (default desc)
        var queryDefaultDesc = new GetParkingLotsQuery(
            HasEvCharging: true,
            SortBy: "availableslots",
            SortOrder: null);

        var result = await _handler.Handle(queryDefaultDesc, CancellationToken.None);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("LOT-EV");
        result.Items[0].HasEvCharging.Should().BeTrue();

        // SortBy = "available" with SortOrder = "asc"
        var queryAsc = new GetParkingLotsQuery(
            SortBy: "available",
            SortOrder: "asc");

        var resultAsc = await _handler.Handle(queryAsc, CancellationToken.None);
        resultAsc.Items[0].Code.Should().Be("LOT-EV");
    }

    [Fact]
    public async Task Handle_WithDistanceDescAndRadiusFilter()
    {
        var lotClose = CreateTestLot("LOT-CLOSE", "Bãi gần", lat: 10.7760m, lng: 106.7000m);
        var lotFar = CreateTestLot("LOT-FAR", "Bãi xa", lat: 10.8500m, lng: 106.8000m);

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lotClose, lotFar });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var query = new GetParkingLotsQuery(
            UserLatitude: 10.7769,
            UserLongitude: 106.7009,
            RadiusMeters: 50_000,
            SortBy: "distance",
            SortOrder: "desc");

        var result = await _handler.Handle(query, CancellationToken.None);

        result.Items.Should().HaveCount(2);
        result.Items[0].Code.Should().Be("LOT-FAR");
        result.Items[1].Code.Should().Be("LOT-CLOSE");
    }

    [Fact]
    public async Task Handle_WithPriceDescAndMinPriceFilter()
    {
        var lot1 = CreateTestLot("LOT-1", "Bãi 1");
        var lot2 = CreateTestLot("LOT-2", "Bãi 2");
        var lot3 = CreateTestLot("LOT-3", "Bãi 3");
        var policy1 = LotPricingPolicy.Create(lot1.Id, 1, DateTime.UtcNow.AddDays(-1), null, PricingTerms.Default with { HourlyPrice = 10_000 });
        var policy2 = LotPricingPolicy.Create(lot2.Id, 1, DateTime.UtcNow.AddDays(-1), null, PricingTerms.Default with { HourlyPrice = 30_000 });

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lot1, lot2, lot3 });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>
            {
                [lot1.Id] = policy1,
                [lot2.Id] = policy2
            });

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        // MinPrice: 20000, SortBy: "price" desc
        var query = new GetParkingLotsQuery(
            MinPrice: 20_000,
            SortBy: "price",
            SortOrder: "desc");

        var result = await _handler.Handle(query, CancellationToken.None);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("LOT-2");
    }

    [Fact]
    public async Task Handle_WithHasAvailableSlotsFalse()
    {
        var lotFull = CreateTestLot("LOT-FULL", "Bãi đầy");
        var lotEmpty = CreateTestLot("LOT-EMPTY", "Bãi trống");

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lotFull, lotEmpty });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>
            {
                [lotFull.Id] = new LotSlotCounts(Total: 10, Available: 0, Reserved: 0, Occupied: 10, Maintenance: 0),
                [lotEmpty.Id] = new LotSlotCounts(Total: 10, Available: 5, Reserved: 0, Occupied: 5, Maintenance: 0)
            });

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var query = new GetParkingLotsQuery(HasAvailableSlots: false);

        var result = await _handler.Handle(query, CancellationToken.None);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("LOT-FULL");
    }

    [Fact]
    public async Task Handle_WithNameAscAndDesc()
    {
        var lotB = CreateTestLot("LOT-B", "Bãi B");
        var lotA = CreateTestLot("LOT-A", "Bãi A");

        _lotRepoMock
            .Setup(r => r.SearchMatchingAsync(It.IsAny<ParkingLotSearchCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lotB, lotA });

        _slotRepoMock
            .Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        _pricingRepoMock
            .Setup(r => r.GetEffectivePoliciesByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotPricingPolicy>());

        _slotRepoMock
            .Setup(r => r.GetLotIdsWithEvSlotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var queryAsc = new GetParkingLotsQuery(SortBy: "name", SortOrder: "asc");
        var resultAsc = await _handler.Handle(queryAsc, CancellationToken.None);
        resultAsc.Items[0].Code.Should().Be("LOT-A");

        var queryDesc = new GetParkingLotsQuery(SortBy: "name", SortOrder: "desc");
        var resultDesc = await _handler.Handle(queryDesc, CancellationToken.None);
        resultDesc.Items[0].Code.Should().Be("LOT-B");
    }
}
