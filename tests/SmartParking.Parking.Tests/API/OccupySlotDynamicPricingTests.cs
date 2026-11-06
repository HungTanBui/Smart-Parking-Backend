using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;
using Xunit;

namespace SmartParking.Parking.Tests.API;

/// <summary>US-6.2: OccupySlot sends Session the dynamic multiplier to lock on the new session (SRS 3.5.2).</summary>
public class OccupySlotDynamicPricingTests
{
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<ILotPricingRepository> _pricing = new();
    private readonly Mock<ISender> _sender = new();
    private readonly ParkingLotGrpcService _service;
    private readonly ParkingLot _lot = ParkingLot.Create("LOT-DP", "Bãi giá động", "1 Đường A", 20);
    private readonly List<string> _calls = [];

    public OccupySlotDynamicPricingTests()
    {
        var hub = new Mock<IHubContext<ParkingHub, IParkingHubClient>>();
        var clients = new Mock<IHubClients<IParkingHubClient>>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(new Mock<IParkingHubClient>().Object);
        clients.Setup(c => c.All).Returns(new Mock<IParkingHubClient>().Object);
        hub.Setup(h => h.Clients).Returns(clients.Object);

        _service = new ParkingLotGrpcService(
            _lots.Object, _slots.Object, _pricing.Object, new Mock<IStaffAssignmentRepository>().Object,
            _sender.Object, hub.Object, new Mock<ILogger<ParkingLotGrpcService>>().Object);

        _lots.Setup(r => r.GetByIdAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);

        var slot = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);
        _sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("occupy"))
            .ReturnsAsync(ParkingSlotDto.From(slot));
    }

    private void Tariff(TimeOnly peakStart, TimeOnly peakEnd, decimal multiplier = 1.5m, int threshold = 85)
    {
        // One window, every day, both triggers at the same multiplier: the tests do not depend on the weekday
        var terms = PricingTerms.Default with
        {
            PeakStart = peakStart, PeakEnd = peakEnd, SecondPeakStart = null, SecondPeakEnd = null, PeakWeekdaysOnly = false,
            PeakMultiplier = multiplier, OccupancyMultiplier = multiplier, MaxDynamicMultiplier = multiplier,
            OccupancyThresholdPercent = threshold
        };
        _pricing.Setup(r => r.GetEffectiveAsync(_lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(LotPricingPolicy.Create(_lot.Id, 2, DateTime.UtcNow.AddDays(-1), null, terms));
    }

    private void Counts(int occupied, int total = 20)
    {
        _slots.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("counts"))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>
            {
                [_lot.Id] = new(total, total - occupied, Reserved: 0, Occupied: occupied, Maintenance: 0)
            });
    }

    /// <summary>A one-hour window around the current Vietnam time, or one that is 12 hours away.</summary>
    private static (TimeOnly Start, TimeOnly End) WindowAroundNow(bool containsNow)
    {
        var nowVn = TimeOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var start = containsNow ? nowVn.AddMinutes(-30) : nowVn.AddHours(12);
        return (start, start.AddHours(1));
    }

    private Task<OccupySlotResponse> OccupyAsync() => _service.OccupySlot(
        new OccupySlotRequest { ParkingLotId = _lot.Id.ToString(), SessionId = Guid.NewGuid().ToString(), LicensePlate = "51H-123.45", SlotCode = "A01" },
        new TestServerCallContext());

    [Fact]
    public async Task OffPeak_HalfFull_SendsMultiplier1()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        Counts(occupied: 10);

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.DynamicMultiplier);
        Assert.Equal(nameof(DynamicPricingReason.None), response.DynamicPricingReason);
    }

    [Fact]
    public async Task DuringPeakWindow_SendsTheLotMultiplier()
    {
        var (start, end) = WindowAroundNow(containsNow: true);
        Tariff(start, end, multiplier: 1.3m);
        Counts(occupied: 10);

        var response = await OccupyAsync();

        Assert.Equal(1.3, response.DynamicMultiplier, 3);
        Assert.Equal(nameof(DynamicPricingReason.PeakHour), response.DynamicPricingReason);
    }

    [Fact]
    public async Task LotMoreThan85PercentFull_SendsTheLotMultiplier_CountedBeforeTheCarTakesItsSlot()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        Counts(occupied: 18); // 90% before this car

        var response = await OccupyAsync();

        Assert.Equal(1.5, response.DynamicMultiplier, 3);
        Assert.Equal(nameof(DynamicPricingReason.HighOccupancy), response.DynamicPricingReason);
        Assert.Equal(["counts", "occupy"], _calls);
    }

    [Theory]
    [InlineData(70, 1.5)] // 75% is above the lot's 70%
    [InlineData(85, 1.0)] // 75% is below the default 85%
    public async Task LotThreshold_DecidesWhenTheLotIsNearlyFull(int threshold, double expected)
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end, threshold: threshold);
        Counts(occupied: 15); // 75%

        Assert.Equal(expected, (await OccupyAsync()).DynamicMultiplier, 3);
    }

    [Fact]
    public async Task CarTakingTheSlotBookedForIt_KeepsMultiplier1_EvenAtPeakAndFull()
    {
        // FR-PAY-004: a booking's price is locked when it is confirmed, not at check-in
        var (start, end) = WindowAroundNow(containsNow: true);
        Tariff(start, end);
        Counts(occupied: 19);
        var booked = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false);
        booked.MarkAsReserved(Guid.NewGuid(), "51H-123.45", DateTime.UtcNow.AddMinutes(10));
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>())).ReturnsAsync(booked);

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.DynamicMultiplier);
        Assert.Equal(nameof(DynamicPricingReason.None), response.DynamicPricingReason);
    }

    [Fact]
    public async Task LotRememberedAsNearlyFull_StaysSurged_Until80Percent()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        typeof(ParkingLot).GetProperty(nameof(ParkingLot.OccupancySurgeActive))!.SetValue(_lot, true);

        Counts(occupied: 17); // 85%: above the 80% release point
        Assert.Equal(1.5, (await OccupyAsync()).DynamicMultiplier, 3);
        _lots.Verify(r => r.SetOccupancySurgeAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);

        Counts(occupied: 16); // 80%: released
        Assert.Equal(1.0, (await OccupyAsync()).DynamicMultiplier);
        _lots.Verify(r => r.SetOccupancySurgeAsync(_lot.Id, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LotCrossingTheThreshold_StoresTheNearlyFullState()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        Counts(occupied: 18);

        await OccupyAsync();

        _lots.Verify(r => r.SetOccupancySurgeAsync(_lot.Id, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CountingFails_CheckInStillSucceedsAtTheNormalPrice()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        _slots.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db down"));

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.DynamicMultiplier);
    }

    [Fact]
    public async Task Exactly85PercentBeforeTheCar_SendsMultiplier1()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        Counts(occupied: 17);

        Assert.Equal(1.0, (await OccupyAsync()).DynamicMultiplier);
    }
}
