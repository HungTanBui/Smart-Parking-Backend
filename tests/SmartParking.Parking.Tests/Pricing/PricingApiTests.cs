using System.Net;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Application.Features.Pricing;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Parking.Tests.Shared;

namespace SmartParking.Parking.Tests.Pricing;

public record PricingData(
    Guid Id, Guid ParkingLotId, int Version, DateTime EffectiveFrom, bool IsCurrent, bool IsScheduled, string Currency,
    int GraceMinutes, int RoundingMinutes, int FirstBlockMinutes, long FirstBlockPrice, long HourlyPrice,
    int ExtendedBlockMinutes, long ExtendedBlockPrice, long OvernightFee, string OvernightStart, string OvernightEnd,
    long MonthlyFee, decimal MaxDynamicMultiplier, DateTime CreatedAt, Guid? CreatedBy);

/// <summary>Integration tests for /api/v1/parking-lots/{id}/pricing (TASK_PARKING_LOT_CRUD, đợt 3).</summary>
[Collection(ParkingApiCollection.Name)]
public class PricingApiTests : ParkingApiTestBase
{
    public PricingApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string PricingUrl(Guid lotId) => $"{ManagerBase}/{lotId}/pricing";
    private static string HistoryUrl(Guid lotId) => $"{ManagerBase}/{lotId}/pricing/history";

    private static Dictionary<string, object?> Tariff(long hourlyPrice = 12_000, DateTime? effectiveFrom = null) => new()
    {
        ["effectiveFrom"] = effectiveFrom,
        ["graceMinutes"] = 10,
        ["roundingMinutes"] = 15,
        ["firstBlockMinutes"] = 60,
        ["firstBlockPrice"] = 25_000L,
        ["hourlyPrice"] = hourlyPrice,
        ["extendedBlockMinutes"] = 720,
        ["extendedBlockPrice"] = 80_000L,
        ["overnightFee"] = 45_000L,
        ["overnightStart"] = "23:00",
        ["overnightEnd"] = "05:30",
        ["monthlyFee"] = 1_500_000L,
        ["maxDynamicMultiplier"] = 1.2m
    };

    private Task<T> SendAsync<T>(IRequest<T> request) =>
        Factory.WithDbAsync(async _ =>
        {
            using var scope = Factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
        });

    [Fact]
    public async Task NewLot_GetsDefaultTariffOfSrs()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await GetAsync<PricingData>(PricingUrl(lot.Id));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var p = result.Data!;
        p.Version.Should().Be(1);
        (p.GraceMinutes, p.RoundingMinutes, p.FirstBlockMinutes, p.FirstBlockPrice, p.HourlyPrice)
            .Should().Be((15, 15, 90, 30_000L, 10_000L));
        (p.ExtendedBlockMinutes, p.ExtendedBlockPrice, p.OvernightFee, p.OvernightStart, p.OvernightEnd, p.MonthlyFee, p.MaxDynamicMultiplier)
            .Should().Be((720, 75_000L, 50_000L, "22:00", "06:00", 1_600_000L, 1.5m));
        result.Body.Should().MatchRegex("\"effectiveFrom\":\"[^\"]+Z\"");

        // The tariff in force is only the version and the prices, for guests and the lot's manager alike
        string[] hidden = ["id", "parkingLotId", "isCurrent", "isScheduled", "currency", "createdAt", "createdBy"];
        ResponseShapeTests.AssertFields(Data(result.Body), hidden, ["version", "effectiveFrom", "hourlyPrice"]);
        ResponseShapeTests.AssertFields(Data((await GetAsync<PricingData>(PricingUrl(lot.Id), manager)).Body), hidden);
    }

    private static JsonElement Data(string body) => JsonDocument.Parse(body).RootElement.GetProperty("data");

    [Fact]
    public async Task SeedLot_HasDefaultTariff()
    {
        var seedId = await Factory.WithDbAsync(db => db.ParkingLots.Where(l => l.Code == ParkingDataSeeder.SeedLotCode).Select(l => l.Id).SingleAsync());

        var result = await GetAsync<PricingData>(PricingUrl(seedId));

        result.Status.Should().Be(HttpStatusCode.OK);
        result.Data!.HourlyPrice.Should().Be(10_000);
    }

    [Fact]
    public async Task Put_CreatesNewVersion_KeepsHistory_NewestFirst()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PricingData>(PricingUrl(lot.Id), Tariff(hourlyPrice: 12_000), manager);
        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Message.Should().Be("Đã tạo phiên bản bảng giá mới.");
        put.Data!.Version.Should().Be(2);
        put.Data.IsCurrent.Should().BeTrue();
        put.Data.OvernightStart.Should().Be("23:00");
        put.Data.MaxDynamicMultiplier.Should().Be(1.2m);
        ResponseShapeTests.AssertFields(Data(put.Body), ["parkingLotId", "currency", "createdAt", "createdBy"], ["id", "isCurrent", "isScheduled"]);

        (await GetAsync<PricingData>(PricingUrl(lot.Id))).Data!.HourlyPrice.Should().Be(12_000);

        var history = await GetAsync<List<PricingData>>(HistoryUrl(lot.Id), manager);
        history.Status.Should().Be(HttpStatusCode.OK);
        history.Data!.Select(v => v.Version).Should().Equal(2, 1);
        history.Data!.Select(v => v.IsCurrent).Should().Equal(true, false);
        history.Data![1].HourlyPrice.Should().Be(10_000, "old versions are never overwritten");
        foreach (var version in Data(history.Body).EnumerateArray())
            ResponseShapeTests.AssertFields(version, ["parkingLotId", "currency", "createdBy"], ["id", "isCurrent", "isScheduled", "createdAt"]);

        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(2);
    }

    [Fact]
    public async Task Put_PartialPayloadFromLayoutEditor_PreservesExistingFields()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PricingData>(
            PricingUrl(lot.Id),
            new
            {
                hourlyPrice = 15_000L,
                overnightFee = 60_000L,
                maxDynamicMultiplier = 1.3m
            },
            manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.Version.Should().Be(2);
        put.Data.HourlyPrice.Should().Be(15_000L);
        put.Data.OvernightFee.Should().Be(60_000L);
        put.Data.MaxDynamicMultiplier.Should().Be(1.3m);
        put.Data.GraceMinutes.Should().Be(15);
    }

    [Fact]
    public async Task FutureVersion_IsScheduled_EffectiveAtT_PicksTheRightVersion()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var beforeV2 = DateTime.UtcNow;
        await Task.Delay(20);
        (await PutAsync<PricingData>(PricingUrl(lot.Id), Tariff(hourlyPrice: 12_000), manager)).Status.Should().Be(HttpStatusCode.OK);

        var future = DateTime.UtcNow.AddDays(7);
        var scheduled = await PutAsync<PricingData>(PricingUrl(lot.Id), Tariff(hourlyPrice: 15_000, effectiveFrom: future), manager);
        scheduled.Status.Should().Be(HttpStatusCode.OK, scheduled.Body);
        scheduled.Data!.Version.Should().Be(3);
        scheduled.Data.IsScheduled.Should().BeTrue();
        scheduled.Data.IsCurrent.Should().BeFalse();
        scheduled.Data.EffectiveFrom.Should().BeCloseTo(future, TimeSpan.FromMilliseconds(1));

        (await GetAsync<PricingData>(PricingUrl(lot.Id))).Data!.Version.Should().Be(2, "the scheduled version is not in force yet");

        var history = (await GetAsync<List<PricingData>>(HistoryUrl(lot.Id), manager)).Data!;
        history.Select(v => v.Version).Should().Equal(3, 2, 1);
        history.Select(v => v.IsCurrent).Should().Equal(false, true, false);

        // Application function for Booking / Payment: tariff in force at time T
        (await SendAsync(new GetEffectivePricingQuery(lot.Id, future.AddDays(1)))).Version.Should().Be(3);
        (await SendAsync(new GetEffectivePricingQuery(lot.Id, DateTime.UtcNow))).Version.Should().Be(2);
        (await SendAsync(new GetEffectivePricingQuery(lot.Id, beforeV2))).Version.Should().Be(1);
    }

    [Fact]
    public async Task EffectiveFrom_InThePast_IsRejected_EmptyMeansNow()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var past = await PutAsync<PricingData>(PricingUrl(lot.Id), Tariff(effectiveFrom: DateTime.UtcNow.AddHours(-1)), manager);
        past.Status.Should().Be(HttpStatusCode.BadRequest);
        past.Errors.Should().ContainKey("effectiveFrom");
        past.Errors!["effectiveFrom"].Should().Contain("Thời điểm áp dụng không được ở quá khứ. Bỏ trống để áp dụng ngay.");

        var now = await PutAsync<PricingData>(PricingUrl(lot.Id), Tariff(), manager);
        now.Data!.EffectiveFrom.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        now.Data.IsCurrent.Should().BeTrue();
    }

    public static TheoryData<string, object?, string> InvalidTariffs => new()
    {
        { "hourlyPrice", -1L, "hourlyPrice" },
        { "monthlyFee", 2_000_000_000L, "monthlyFee" },
        { "graceMinutes", 0, "graceMinutes" },
        { "roundingMinutes", -5, "roundingMinutes" },
        { "firstBlockMinutes", 1440, "firstBlockMinutes" },
        { "firstBlockMinutes", 0, "firstBlockMinutes" },
        { "extendedBlockMinutes", 0, "extendedBlockMinutes" },
        { "maxDynamicMultiplier", 1.6m, "maxDynamicMultiplier" },
        { "maxDynamicMultiplier", 0.9m, "maxDynamicMultiplier" },
        { "overnightStart", "25:00", "overnightStart" },
        { "overnightEnd", "23:00", "overnightEnd" },
        { "hourlyPrice", null, "hourlyPrice" },
        { "overnightEnd", null, "overnightEnd" }
    };

    [Theory]
    [MemberData(nameof(InvalidTariffs))]
    public async Task InvalidTariff_Returns400(string field, object? value, string errorField)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var body = Tariff();
        body[field] = value;
        var result = await PutAsync<PricingData>(PricingUrl(lot.Id), body, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey(errorField);
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);
    }

    [Fact]
    public async Task Prices_Zero_AndMultiplierBounds_AreAccepted()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var body = Tariff();
        body["hourlyPrice"] = 0L;
        body["maxDynamicMultiplier"] = 1.5m;

        (await PutAsync<PricingData>(PricingUrl(lot.Id), body, manager)).Status.Should().Be(HttpStatusCode.OK);
        body["maxDynamicMultiplier"] = 1.0m;
        (await PutAsync<PricingData>(PricingUrl(lot.Id), body, manager)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Permissions_And_Visibility()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        (await GetAsync<PricingData>(PricingUrl(lot.Id))).Status.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync(HistoryUrl(lot.Id))).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the history is not public");
        (await GetAsync<object>(HistoryUrl(lot.Id), NewUser())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PutAsync<object>(PricingUrl(lot.Id), Tariff(), null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await PutAsync<object>(PricingUrl(lot.Id), Tariff(), NewManager())).Status.Should().Be(HttpStatusCode.NotFound, "another manager's lot");
        (await PutAsync<object>(PricingUrl(lot.Id), Tariff(), NewAdmin())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<PricingData>(PricingUrl(Guid.NewGuid()))).Status.Should().Be(HttpStatusCode.NotFound);
        (await PutAsync<PricingData>(PricingUrl(Guid.NewGuid()), Tariff(), manager)).Status.Should().Be(HttpStatusCode.NotFound);

        await PostAsync<object>(DeactivateUrl(lot.Id), null, NewAdmin());
        (await GetAsync<PricingData>(PricingUrl(lot.Id))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<PricingData>(PricingUrl(lot.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
    }
}
