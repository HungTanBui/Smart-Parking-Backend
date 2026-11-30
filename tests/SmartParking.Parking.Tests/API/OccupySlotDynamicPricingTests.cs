using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Parking.Tests.Infrastructure;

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
        var prepHandler = new PrepareOccupySlotHandler(
            _lots.Object, _slots.Object, _pricing.Object, new Mock<ILogger<PrepareOccupySlotHandler>>().Object);
        _sender.Setup(s => s.Send(It.IsAny<PrepareOccupySlotQuery>(), It.IsAny<CancellationToken>()))
            .Returns((PrepareOccupySlotQuery q, CancellationToken ct) => prepHandler.Handle(q, ct));

        _service = new ParkingLotGrpcService(
            _sender.Object, new Mock<ILogger<ParkingLotGrpcService>>().Object);

        _lots.Setup(r => r.GetByIdAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);

        var slot = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);
        _sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("occupy"))
            .ReturnsAsync(ParkingSlotDto.From(slot));
    }

    /// <summary>
    /// Sets the lot's tariff to one peak window every day.
    /// </summary>
    /// <param name="peakStart">Window start, Vietnam time.</param>
    /// <param name="peakEnd">Window end, Vietnam time.</param>
    /// <param name="multiplier">Peak multiplier and cap.</param>
    private void Tariff(TimeOnly peakStart, TimeOnly peakEnd, decimal multiplier = 1.5m)
    {
        // One window, every day: the tests do not depend on the weekday
        var terms = (PricingTerms.Default with
        {
            PeakStart = peakStart, PeakEnd = peakEnd, SecondPeakStart = null, SecondPeakEnd = null, PeakWeekdaysOnly = false,
            PeakMultiplier = multiplier, MaxDynamicMultiplier = multiplier
        }).LegacyScheduled();
        _pricing.Setup(r => r.GetEffectiveAsync(_lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(LotPricingPolicy.Create(_lot.Id, 2, DateTime.UtcNow.AddDays(-1), null, terms));
    }

    /// <summary>
    /// Sets the lot's slot counts and records when they are read.
    /// </summary>
    /// <param name="occupied">Occupied slots.</param>
    /// <param name="total">All slots.</param>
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

    /// <summary>Team decision 25/11: a full lot outside peak hours no longer raises the price.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task LotNearlyFull_OffPeak_SendsMultiplier1()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        Tariff(start, end);
        Counts(occupied: 20); // 100% before this car

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.DynamicMultiplier);
        Assert.Equal(nameof(DynamicPricingReason.None), response.DynamicPricingReason);
    }

    /// <summary>A full lot in peak hours gets only the peak multiplier, and the slot counts are not even read.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task LotNearlyFull_InPeak_SendsOnlyThePeakMultiplier()
    {
        var (start, end) = WindowAroundNow(containsNow: true);
        Tariff(start, end, multiplier: 1.2m);
        Counts(occupied: 19);

        var response = await OccupyAsync();

        Assert.Equal(1.2, response.DynamicMultiplier, 3);
        Assert.Equal(nameof(DynamicPricingReason.PeakHour), response.DynamicPricingReason);
        Assert.DoesNotContain("counts", _calls);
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
}
