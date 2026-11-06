using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Pricing;

public record PeakPricingData(
    int Version, decimal MaxDynamicMultiplier, string PeakStart, string PeakEnd, long HourlyPrice, int OccupancyThresholdPercent,
    string? SecondPeakStart, string? SecondPeakEnd, bool PeakWeekdaysOnly, decimal PeakMultiplier, decimal OccupancyMultiplier);

public record DynamicPricingStatusData(
    bool Active, decimal Multiplier, string Reason, string PeakStart, string PeakEnd, double OccupancyRate, int OccupancyThresholdPercent,
    string? SecondPeakStart, string? SecondPeakEnd, bool PeakWeekdaysOnly, decimal PeakMultiplier, decimal OccupancyMultiplier,
    decimal MaxDynamicMultiplier);

/// <summary>US-6.2: the lot's manager sets the peak window and the occupancy threshold of dynamic pricing in the tariff.</summary>
[Collection(ParkingApiCollection.Name)]
public class PricingPeakWindowApiTests : ParkingApiTestBase
{
    public PricingPeakWindowApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string PricingUrl(Guid lotId) => $"{ManagerBase}/{lotId}/pricing";

    [Fact]
    public async Task NewLot_HasTheSrsDynamicPricingDefaults()
    {
        var lot = await CreateOkAsync(NewManager());

        var result = await GetAsync<PeakPricingData>(PricingUrl(lot.Id));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var d = result.Data!;
        (d.PeakStart, d.PeakEnd, d.SecondPeakStart, d.SecondPeakEnd, d.PeakWeekdaysOnly).Should().Be(("07:00", "09:00", "17:00", "19:00", true));
        (d.PeakMultiplier, d.OccupancyMultiplier, d.MaxDynamicMultiplier, d.OccupancyThresholdPercent).Should().Be((1.2m, 1.3m, 1.5m, 85));
    }

    [Fact]
    public async Task Put_SetsMultipliersSecondWindowAndWeekdays_AndANewVersionWithoutThemKeepsThem()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 12_000L, peakMultiplier = 1.1m, occupancyMultiplier = 1.4m, peakWeekdaysOnly = false,
            secondPeakStart = "11:00", secondPeakEnd = "13:00"
        }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        (put.Data!.PeakMultiplier, put.Data.OccupancyMultiplier, put.Data.PeakWeekdaysOnly, put.Data.SecondPeakStart, put.Data.SecondPeakEnd)
            .Should().Be((1.1m, 1.4m, false, "11:00", "13:00"));

        var next = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 15_000L }, manager);
        (next.Data!.PeakMultiplier, next.Data.OccupancyMultiplier, next.Data.PeakWeekdaysOnly, next.Data.SecondPeakStart)
            .Should().Be((1.1m, 1.4m, false, "11:00"));
    }

    [Fact]
    public async Task Put_EmptySecondWindow_RemovesIt()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, secondPeakStart = "", secondPeakEnd = "" }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        (put.Data!.SecondPeakStart, put.Data.SecondPeakEnd).Should().Be(((string?)null, (string?)null));
    }

    [Theory]
    [InlineData("peakMultiplier", 1.6)]
    [InlineData("peakMultiplier", 0.9)]
    [InlineData("occupancyMultiplier", 1.51)]
    public async Task TriggerMultiplier_OutsideOneToOnePointFive_Returns400(string field, double value)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new Dictionary<string, object?> { ["hourlyPrice"] = 10_000L, [field] = value }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey(field);
    }

    [Theory]
    [InlineData("11:00", "", "secondPeakEnd")]
    [InlineData("", "13:00", "secondPeakEnd")]
    [InlineData("11:00", "11:00", "secondPeakEnd")]
    [InlineData("25:00", "13:00", "secondPeakStart")]
    public async Task InvalidSecondWindow_Returns400(string start, string end, string errorField)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, secondPeakStart = start, secondPeakEnd = end }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey(errorField);
    }

    [Fact]
    public async Task Put_SetsTheOccupancyThreshold_AndANewVersionWithoutItKeepsIt()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 12_000L, occupancyThresholdPercent = 70 }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.OccupancyThresholdPercent.Should().Be(70);

        var next = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 15_000L }, manager);

        next.Status.Should().Be(HttpStatusCode.OK, next.Body);
        (next.Data!.Version, next.Data.OccupancyThresholdPercent).Should().Be((3, 70));
        (await GetAsync<PeakPricingData>(PricingUrl(lot.Id))).Data!.OccupancyThresholdPercent.Should().Be(70);
        (await GetAsync<DynamicPricingStatusData>(DynamicUrl(lot.Id))).Data!.OccupancyThresholdPercent.Should().Be(70);
    }

    [Theory]
    [InlineData(69)]
    [InlineData(96)]
    [InlineData(0)]
    [InlineData(100)]
    public async Task OccupancyThreshold_OutsideTheAllowedRange_Returns400(int threshold)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, occupancyThresholdPercent = threshold }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey("occupancyThresholdPercent");
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);
    }

    [Theory]
    [InlineData(70)]
    [InlineData(95)]
    public async Task OccupancyThreshold_AtTheLimits_IsAccepted(int threshold)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, occupancyThresholdPercent = threshold }, manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.OccupancyThresholdPercent.Should().Be(threshold);
    }

    [Fact]
    public async Task Put_SetsThePeakWindow_AndANewVersionWithoutItKeepsTheWindow()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakPricingData>(
            PricingUrl(lot.Id), new { hourlyPrice = 12_000L, peakStart = "07:00", peakEnd = "09:30" }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        (put.Data!.PeakStart, put.Data.PeakEnd).Should().Be(("07:00", "09:30"));

        var next = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), new { hourlyPrice = 15_000L }, manager);

        next.Status.Should().Be(HttpStatusCode.OK, next.Body);
        (next.Data!.Version, next.Data.PeakStart, next.Data.PeakEnd).Should().Be((3, "07:00", "09:30"));
        (await GetAsync<PeakPricingData>(PricingUrl(lot.Id))).Data!.PeakEnd.Should().Be("09:30");
    }

    [Fact]
    public async Task PeakWindow_MayCrossMidnight()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakPricingData>(
            PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakStart = "22:00", peakEnd = "02:00" }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
    }

    private static string DynamicUrl(Guid lotId) => $"/api/v1/parking-lots/{lotId}/dynamic-pricing";

    /// <summary>"HH:mm" of the current Vietnam time shifted by <paramref name="minutes"/>.</summary>
    private static string VnClock(int minutes) => DateTime.UtcNow.AddHours(7).AddMinutes(minutes).ToString("HH:mm");

    [Fact]
    public async Task DynamicPricing_InsideThePeakWindow_IsActiveForGuests()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        (await PutAsync<PeakPricingData>(PricingUrl(lot.Id),
            new
            {
                hourlyPrice = 10_000L, peakMultiplier = 1.3m, peakStart = VnClock(-30), peakEnd = VnClock(30),
                secondPeakStart = "", secondPeakEnd = "", peakWeekdaysOnly = false
            }, manager))
            .Status.Should().Be(HttpStatusCode.OK);

        var result = await GetAsync<DynamicPricingStatusData>(DynamicUrl(lot.Id));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data.Should().Be(new DynamicPricingStatusData(true, 1.3m, "PeakHour", VnClock(-30), VnClock(30), 0, 85, null, null, false, 1.3m, 1.3m, 1.5m));
    }

    [Fact]
    public async Task DynamicPricing_OutsideThePeakWindow_OnAnEmptyLot_IsNotActive()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        (await PutAsync<PeakPricingData>(PricingUrl(lot.Id),
            new { hourlyPrice = 10_000L, peakStart = VnClock(360), peakEnd = VnClock(420), secondPeakStart = "", secondPeakEnd = "" }, manager))
            .Status.Should().Be(HttpStatusCode.OK);

        var result = await GetAsync<DynamicPricingStatusData>(DynamicUrl(lot.Id));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        (result.Data!.Active, result.Data.Multiplier, result.Data.Reason).Should().Be((false, 1.0m, "None"));
    }

    [Fact]
    public async Task DynamicPricing_UnknownLot_Returns404()
    {
        (await GetAsync<DynamicPricingStatusData>(DynamicUrl(Guid.NewGuid()))).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("17:00", "17:00", "peakEnd")]
    [InlineData("25:00", "19:00", "peakStart")]
    [InlineData("17:00", "7pm", "peakEnd")]
    [InlineData("17:00", null, "peakEnd")]
    [InlineData(null, "19:00", "peakStart")]
    public async Task InvalidPeakWindow_Returns400(string? start, string? end, string errorField)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var body = new Dictionary<string, object?> { ["hourlyPrice"] = 10_000L };
        if (start != null) body["peakStart"] = start;
        if (end != null) body["peakEnd"] = end;

        var result = await PutAsync<PeakPricingData>(PricingUrl(lot.Id), body, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey(errorField);
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);
    }
}
