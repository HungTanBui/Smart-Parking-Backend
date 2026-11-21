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

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Parking sends its weekly peak schedule instead of a multiplier at one instant: GetLotPricingResponse.peak_windows
/// (legacy two-window tariffs converted, capped), OccupySlotResponse.occupancy_multiplier and peak_windows, with
/// dynamic_multiplier keeping its meaning for Session versions that do not know the new fields.
/// </summary>
public class PeakWindowsGrpcTests
{
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<ILotPricingRepository> _pricing = new();
    private readonly ParkingLotGrpcService _service;
    private readonly ParkingLot _lot = ParkingLot.Create("LOT-PW", "Bãi lịch cao điểm", "1 Đường A", 20);

    /// <summary>
    /// Wires the gRPC service to the real handlers with mocked repositories.
    /// </summary>
    public PeakWindowsGrpcTests()
    {
        _lots.Setup(r => r.GetSummaryAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);
        _lots.Setup(r => r.GetByIdAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);
        var sender = new Mock<ISender>();
        var pricingHandler = new GetLotPricingForGrpcHandler(_lots.Object, _pricing.Object);
        sender.Setup(s => s.Send(It.IsAny<GetLotPricingForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotPricingForGrpcQuery q, CancellationToken ct) => pricingHandler.Handle(q, ct));
        var prepHandler = new PrepareOccupySlotHandler(
            _lots.Object, _slots.Object, _pricing.Object, new Mock<ILogger<PrepareOccupySlotHandler>>().Object);
        sender.Setup(s => s.Send(It.IsAny<PrepareOccupySlotQuery>(), It.IsAny<CancellationToken>()))
            .Returns((PrepareOccupySlotQuery q, CancellationToken ct) => prepHandler.Handle(q, ct));
        var slot = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);
        sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(ParkingSlotDto.From(slot));
        _service = new ParkingLotGrpcService(sender.Object, Mock.Of<ILogger<ParkingLotGrpcService>>());
    }

    /// <summary>
    /// Makes the terms the lot's tariff in force.
    /// </summary>
    /// <param name="terms">Tariff.</param>
    private void GivenTariff(PricingTerms terms) =>
        _pricing.Setup(r => r.GetEffectiveAsync(_lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(LotPricingPolicy.Create(_lot.Id, 1, DateTime.UtcNow.AddDays(-1), null, terms));

    /// <summary>
    /// Sets the number of occupied slots out of 20.
    /// </summary>
    /// <param name="occupied">Occupied slots.</param>
    private void Counts(int occupied) =>
        _slots.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts> { [_lot.Id] = new(20, 20 - occupied, Reserved: 0, Occupied: occupied, Maintenance: 0) });

    /// <summary>
    /// Calls GetLotPricing.
    /// </summary>
    /// <returns>The response.</returns>
    private Task<GetLotPricingResponse> PricingAsync() =>
        _service.GetLotPricing(new GetLotPricingRequest { ParkingLotId = _lot.Id.ToString() }, new TestServerCallContext());

    /// <summary>
    /// Calls OccupySlot for slot A01.
    /// </summary>
    /// <returns>The response.</returns>
    private Task<OccupySlotResponse> OccupyAsync() => _service.OccupySlot(
        new OccupySlotRequest { ParkingLotId = _lot.Id.ToString(), SessionId = Guid.NewGuid().ToString(), LicensePlate = "51H-123.45", SlotCode = "A01" },
        new TestServerCallContext());

    /// <summary>
    /// A window around the current Vietnam time, or one that is 12 hours away.
    /// </summary>
    /// <param name="containsNow">Whether the window contains now.</param>
    /// <returns>Start and end.</returns>
    private static (TimeOnly Start, TimeOnly End) WindowAroundNow(bool containsNow)
    {
        var nowVn = TimeOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var start = containsNow ? nowVn.AddMinutes(-30) : nowVn.AddHours(12);
        return (start, start.AddHours(1));
    }

    /// <summary>The weekly schedule is sent with HH:mm times, ISO days and the window multiplier.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_SendsTheWeeklySchedule()
    {
        GivenTariff(PricingTerms.Default with
        {
            PeakWindows =
            [
                new PeakWindow(new TimeOnly(17, 0), new TimeOnly(19, 0), PeakDays.Weekdays, 1.4m),
                new PeakWindow(new TimeOnly(22, 0), new TimeOnly(2, 0), PeakDays.Saturday | PeakDays.Sunday)
            ]
        });

        var response = await PricingAsync();

        Assert.Equal(2, response.PeakWindows.Count);
        Assert.Equal("17:00", response.PeakWindows[0].Start);
        Assert.Equal("19:00", response.PeakWindows[0].End);
        Assert.Equal([1, 2, 3, 4, 5], response.PeakWindows[0].IsoDays);
        Assert.Equal(1.4, response.PeakWindows[0].Multiplier, 3);
        Assert.Equal("02:00", response.PeakWindows[1].End);
        Assert.Equal([6, 7], response.PeakWindows[1].IsoDays);
        Assert.Equal(1.2, response.PeakWindows[1].Multiplier, 3);
    }

    /// <summary>A legacy tariff (no schedule) is converted: both windows, weekdays only, the shared multiplier.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_LegacyTariff_IsConvertedToWindows()
    {
        GivenTariff(PricingTerms.Default);

        var response = await PricingAsync();

        Assert.Equal(2, response.PeakWindows.Count);
        Assert.Equal(("07:00", "09:00"), (response.PeakWindows[0].Start, response.PeakWindows[0].End));
        Assert.Equal(("17:00", "19:00"), (response.PeakWindows[1].Start, response.PeakWindows[1].End));
        Assert.All(response.PeakWindows, w => Assert.Equal([1, 2, 3, 4, 5], w.IsoDays));
        Assert.All(response.PeakWindows, w => Assert.Equal(1.2, w.Multiplier, 3));
    }

    /// <summary>A legacy tariff open to every day sends all seven ISO days.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_LegacyEveryDay_SendsSevenDays()
    {
        GivenTariff(PricingTerms.Default with { PeakWeekdaysOnly = false, SecondPeakStart = null, SecondPeakEnd = null });

        var response = await PricingAsync();

        Assert.Single(response.PeakWindows);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], response.PeakWindows[0].IsoDays);
    }

    /// <summary>No peak hours (empty schedule, even with the legacy summary) sends no window.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_EmptySchedule_SendsNoWindows()
    {
        GivenTariff((PricingTerms.Default with { PeakWindows = [] }).WithLegacySummary());

        var response = await PricingAsync();

        Assert.Empty(response.PeakWindows);
    }

    /// <summary>Every window multiplier is capped by the tariff's cap and never below 1.0.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_CapsWindowMultipliers()
    {
        GivenTariff(PricingTerms.Default with
        {
            MaxDynamicMultiplier = 1.3m,
            PeakWindows = [new PeakWindow(new TimeOnly(17, 0), new TimeOnly(19, 0), PeakDays.All, 1.5m)]
        });

        var response = await PricingAsync();

        Assert.Equal(1.3, response.PeakWindows[0].Multiplier, 3);
        Assert.Equal(1.3, response.MaxDynamicMultiplier, 3);
    }

    /// <summary>The pure projection drops empty windows and windows without days, and applies the cap.</summary>
    [Fact]
    public void Projection_DropsEmptyWindows_AndAppliesCap()
    {
        var terms = PricingTerms.Default with
        {
            MaxDynamicMultiplier = 1.25m,
            PeakWindows =
            [
                new PeakWindow(new TimeOnly(10, 0), new TimeOnly(10, 0), PeakDays.All, 1.2m),
                new PeakWindow(new TimeOnly(11, 0), new TimeOnly(12, 0), PeakDays.None, 1.2m),
                new PeakWindow(new TimeOnly(13, 0), new TimeOnly(14, 0), PeakDays.Monday, 1.5m)
            ]
        };

        var windows = PeakWindowProjection.ToMessages(terms);

        var only = Assert.Single(windows);
        Assert.Equal(new TimeOnly(13, 0), only.Start);
        Assert.Equal([1], only.IsoDays);
        Assert.Equal(1.25m, only.Multiplier);
    }

    /// <summary>The removed fields are gone from the proto and their numbers are not reused.</summary>
    [Fact]
    public void Proto_AtUtcAndPeakMultiplierAtAreRemoved()
    {
        Assert.Null(typeof(GetLotPricingRequest).GetProperty("AtUtc"));
        Assert.Null(typeof(GetLotPricingResponse).GetProperty("PeakMultiplierAt"));
        Assert.Null(GetLotPricingRequest.Descriptor.FindFieldByNumber(2));
        Assert.Null(GetLotPricingResponse.Descriptor.FindFieldByNumber(15));
        Assert.Equal("peak_windows", GetLotPricingResponse.Descriptor.FindFieldByNumber(16).Name);
        Assert.Equal("occupancy_multiplier", OccupySlotResponse.Descriptor.FindFieldByNumber(18).Name);
        Assert.Equal("peak_windows", OccupySlotResponse.Descriptor.FindFieldByNumber(19).Name);
    }

    /// <summary>Walk-in at a peak window, lot not nearly full: dynamic 1.3 as before, occupancy 1.0, schedule sent.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_InPeakNotFull_OccupancyIsOne_DynamicKeepsItsMeaning()
    {
        var (start, end) = WindowAroundNow(containsNow: true);
        GivenTariff(PricingTerms.Default with
        {
            PeakWindows = [new PeakWindow(start, end, PeakDays.All, 1.3m)], OccupancyMultiplier = 1.4m, MaxDynamicMultiplier = 1.5m
        });
        Counts(occupied: 10);
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false));

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.3, response.DynamicMultiplier, 3);
        Assert.Equal(1.0, response.OccupancyMultiplier, 3);
        Assert.Single(response.PeakWindows);
    }

    /// <summary>Nearly full: occupancy_multiplier is the tariff's value capped; dynamic is the larger of peak and occupancy.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_NearlyFull_SendsCappedOccupancy()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        GivenTariff(PricingTerms.Default with
        {
            PeakWindows = [new PeakWindow(start, end, PeakDays.All, 1.2m)], OccupancyMultiplier = 1.4m, MaxDynamicMultiplier = 1.25m
        });
        Counts(occupied: 18);
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false));

        var response = await OccupyAsync();

        Assert.Equal(1.25, response.OccupancyMultiplier, 3);
        Assert.Equal(1.25, response.DynamicMultiplier, 3);
    }

    /// <summary>A booked slot: occupancy 1.0 (never 0, so Session knows Parking is new), dynamic 1.0, but the schedule is sent.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_BookedSlot_OccupancyOne_StillSendsSchedule()
    {
        var (start, end) = WindowAroundNow(containsNow: true);
        GivenTariff(PricingTerms.Default with { PeakWindows = [new PeakWindow(start, end, PeakDays.All, 1.3m)] });
        Counts(occupied: 19);
        var booked = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false);
        booked.MarkAsReserved(Guid.NewGuid(), "51H-123.45", DateTime.UtcNow.AddMinutes(10));
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>())).ReturnsAsync(booked);

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.DynamicMultiplier);
        Assert.Equal(1.0, response.OccupancyMultiplier);
        Assert.Single(response.PeakWindows);
    }

    /// <summary>Review L3: a lot that cannot be resolved gets no schedule (normal price, as in Sprint5), occupancy 1.0.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_UnknownLot_SendsNoPeakWindows()
    {
        GivenTariff(PricingTerms.Default);

        var response = await _service.OccupySlot(
            new OccupySlotRequest { ParkingLotId = Guid.NewGuid().ToString(), SessionId = Guid.NewGuid().ToString(), LicensePlate = "51H-123.45", SlotCode = "A01" },
            new TestServerCallContext());

        Assert.True(response.Success);
        Assert.Empty(response.PeakWindows);
        Assert.Equal(1.0, response.OccupancyMultiplier);
    }

    /// <summary>When counting fails the check-in succeeds with occupancy 1.0 (not 0) and the schedule.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_CountingFails_OccupancyStillOne()
    {
        var (start, end) = WindowAroundNow(containsNow: false);
        GivenTariff(PricingTerms.Default with { PeakWindows = [new PeakWindow(start, end, PeakDays.All, 1.3m)] });
        _slots.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db down"));

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.OccupancyMultiplier);
        Assert.Equal(1.0, response.DynamicMultiplier);
    }
}
