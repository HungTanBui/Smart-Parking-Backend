using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Pricing;

/// <summary>Peak window as returned by the API.</summary>
/// <param name="Start">Local start "HH:mm".</param>
/// <param name="End">Local end "HH:mm".</param>
/// <param name="Days">ISO days (1 = Monday … 7 = Sunday).</param>
/// <param name="Multiplier">Own multiplier; null = shared one.</param>
public record PeakWindowData(string Start, string End, int[] Days, decimal? Multiplier);

/// <summary>Peak fields of a tariff version as returned by the API.</summary>
/// <param name="Version">Version number.</param>
/// <param name="PeakStart">Legacy first peak start.</param>
/// <param name="PeakEnd">Legacy first peak end.</param>
/// <param name="SecondPeakStart">Legacy second peak start, or null.</param>
/// <param name="SecondPeakEnd">Legacy second peak end, or null.</param>
/// <param name="PeakWeekdaysOnly">Legacy weekdays-only flag.</param>
/// <param name="PeakMultiplier">Shared peak multiplier.</param>
/// <param name="PeakWindows">Weekly schedule.</param>
public record PeakScheduleData(
    int Version, string PeakStart, string PeakEnd, string? SecondPeakStart, string? SecondPeakEnd, bool PeakWeekdaysOnly,
    decimal PeakMultiplier, PeakWindowData[] PeakWindows);

/// <summary>Dynamic pricing status as returned by the API.</summary>
/// <param name="Active">Whether a dynamic price applies now.</param>
/// <param name="Multiplier">Multiplier applied now.</param>
/// <param name="Reason">Why the multiplier applies.</param>
/// <param name="PeakWindows">Whole weekly schedule.</param>
/// <param name="TodayPeakWindows">Windows starting today.</param>
public record DynamicScheduleData(bool Active, decimal Multiplier, string Reason, PeakWindowData[] PeakWindows, PeakWindowData[] TodayPeakWindows);

/// <summary>
/// Weekly peak-hour schedule through the API: the lot's manager saves any number of windows with their own days and
/// multipliers; existing tariffs and older clients keep working.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class PeakScheduleApiTests : ParkingApiTestBase
{
    /// <summary>Uses the shared Parking API host.</summary>
    /// <param name="factory">Test host with a SQL Server database.</param>
    public PeakScheduleApiTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>Manager tariff route of a lot.</summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string PricingUrl(Guid lotId) => $"{ManagerBase}/{lotId}/pricing";
    /// <summary>Manager tariff history route of a lot.</summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string HistoryUrl(Guid lotId) => $"{ManagerBase}/{lotId}/pricing/history";
    /// <summary>Public current-tariff route of a lot.</summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string PublicPricingUrl(Guid lotId) => $"/api/v1/parking-lots/{lotId}/pricing";
    /// <summary>Public dynamic-pricing status route of a lot.</summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string DynamicUrl(Guid lotId) => $"/api/v1/parking-lots/{lotId}/dynamic-pricing";

    private static readonly object[] MallSchedule =
    [
        new { start = "07:00", end = "09:00", days = new[] { 1, 2, 3, 4, 5 } },
        new { start = "17:00", end = "19:00", days = new[] { 1, 2, 3, 4, 5 } },
        new { start = "10:00", end = "22:00", days = new[] { 6, 7 }, multiplier = 1.4m },
        new { start = "19:00", end = "23:00", days = new[] { 5 }, multiplier = 1.3m },
    ];

    /// <summary>A new lot shows its default two weekday windows as a schedule.</summary>
    [Fact]
    public async Task NewLot_ExposesTheDefaultTwoWindowsAsASchedule()
    {
        var lot = await CreateOkAsync(NewManager());

        var result = await GetAsync<PeakScheduleData>(PricingUrl(lot.Id));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.PeakWindows.Should().BeEquivalentTo(new[]
        {
            new PeakWindowData("07:00", "09:00", [1, 2, 3, 4, 5], null),
            new PeakWindowData("17:00", "19:00", [1, 2, 3, 4, 5], null),
        }, o => o.WithStrictOrdering());
    }

    /// <summary>A saved schedule is returned by every tariff route and summarised in the legacy fields.</summary>
    [Fact]
    public async Task Put_SavesTheWeeklySchedule_AndSummarisesItInTheLegacyFields()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = MallSchedule }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.PeakWindows.Should().HaveCount(4);
        put.Data.PeakWindows[2].Should().BeEquivalentTo(new PeakWindowData("10:00", "22:00", [6, 7], 1.4m));
        put.Data.PeakWindows[3].Should().BeEquivalentTo(new PeakWindowData("19:00", "23:00", [5], 1.3m));
        (put.Data.PeakStart, put.Data.PeakEnd, put.Data.SecondPeakStart, put.Data.SecondPeakEnd, put.Data.PeakWeekdaysOnly)
            .Should().Be(("07:00", "09:00", "17:00", "19:00", false));

        // Read back from the database through the public and history endpoints
        (await GetAsync<PeakScheduleData>(PublicPricingUrl(lot.Id))).Data!.PeakWindows.Should().HaveCount(4);
        var history = await GetAsync<List<PeakScheduleData>>(HistoryUrl(lot.Id), manager);
        history.Data!.Should().HaveCount(2);
        history.Data![0].PeakWindows.Should().HaveCount(4);
        history.Data[1].PeakWindows.Should().HaveCount(2, "the first version keeps its legacy windows");
    }

    /// <summary>A new version that does not send a schedule keeps the current one.</summary>
    [Fact]
    public async Task NewVersionWithoutSchedule_KeepsTheSchedule()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        (await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = MallSchedule }, manager))
            .Status.Should().Be(HttpStatusCode.OK);

        var next = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 12_000L }, manager);

        next.Status.Should().Be(HttpStatusCode.OK, next.Body);
        (next.Data!.Version, next.Data.PeakWindows.Length).Should().Be((3, 4));
    }

    /// <summary>
    /// An older client changing the legacy peak fields of a schedule they fully describe (two weekday windows, shared
    /// multiplier) replaces the schedule with them.
    /// </summary>
    [Fact]
    public async Task OlderClientEditingTheLegacyWindows_OfATwoWindowSchedule_ReplacesTheSchedule()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        (await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 10_000L,
            peakWindows = new object[]
            {
                new { start = "06:30", end = "08:30", days = new[] { 1, 2, 3, 4, 5 } },
                new { start = "17:00", end = "19:00", days = new[] { 1, 2, 3, 4, 5 } },
            }
        }, manager)).Status.Should().Be(HttpStatusCode.OK);

        var legacy = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id),
            new { hourlyPrice = 10_000L, peakStart = "06:00", peakEnd = "08:00", secondPeakStart = "", secondPeakEnd = "", peakWeekdaysOnly = true },
            manager);

        legacy.Status.Should().Be(HttpStatusCode.OK, legacy.Body);
        legacy.Data!.PeakWindows.Should().BeEquivalentTo(new[] { new PeakWindowData("06:00", "08:00", [1, 2, 3, 4, 5], null) });
    }

    /// <summary>
    /// An older client changing the legacy peak fields of a weekly schedule they cannot describe is refused, so the
    /// weekend windows and own multipliers it never showed are not lost.
    /// </summary>
    [Fact]
    public async Task OlderClientEditingTheLegacyWindows_OfAWeeklySchedule_Returns400_AndKeepsTheSchedule()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        (await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = MallSchedule }, manager))
            .Status.Should().Be(HttpStatusCode.OK);

        var legacy = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id),
            new { hourlyPrice = 10_000L, peakStart = "06:00", peakEnd = "08:00", secondPeakStart = "17:00", secondPeakEnd = "19:00", peakWeekdaysOnly = false },
            manager);

        legacy.Status.Should().Be(HttpStatusCode.BadRequest, legacy.Body);
        legacy.ErrorCode.Should().Be("PEAK_SCHEDULE_CLIENT_OUTDATED");
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(2);
        (await GetAsync<PeakScheduleData>(PricingUrl(lot.Id))).Data!.PeakWindows.Should().HaveCount(4);
    }

    /// <summary>
    /// Older clients always send the legacy peak fields back; when they are unchanged (the summary they were shown),
    /// the weekly schedule is kept while the other prices change.
    /// </summary>
    [Fact]
    public async Task OlderClientResendingUnchangedLegacyFields_KeepsTheWeeklySchedule()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var saved = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = MallSchedule }, manager);
        saved.Status.Should().Be(HttpStatusCode.OK);

        var next = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 12_000L,
            peakStart = saved.Data!.PeakStart,
            peakEnd = saved.Data.PeakEnd,
            secondPeakStart = saved.Data.SecondPeakStart,
            secondPeakEnd = saved.Data.SecondPeakEnd,
            peakWeekdaysOnly = saved.Data.PeakWeekdaysOnly,
        }, manager);

        next.Status.Should().Be(HttpStatusCode.OK, next.Body);
        next.Data!.PeakWindows.Should().HaveCount(4);
        next.Data.PeakWindows[2].Should().BeEquivalentTo(new PeakWindowData("10:00", "22:00", [6, 7], 1.4m));
    }

    /// <summary>An empty schedule means no peak hours.</summary>
    [Fact]
    public async Task EmptySchedule_TurnsPeakHoursOff()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var put = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = Array.Empty<object>() }, manager);

        put.Status.Should().Be(HttpStatusCode.OK, put.Body);
        put.Data!.PeakWindows.Should().BeEmpty();
        var status = await GetAsync<DynamicScheduleData>(DynamicUrl(lot.Id));
        (status.Data!.Active, status.Data.PeakWindows.Length).Should().Be((false, 0));
    }

    /// <summary>The status applies today's matching window with its own multiplier and lists today's windows.</summary>
    [Fact]
    public async Task DynamicPricing_UsesTheMatchingWindowOfToday_WithItsOwnMultiplier()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var vnNow = DateTime.UtcNow.AddHours(7);
        var today = vnNow.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)vnNow.DayOfWeek;
        var otherDay = today % 7 + 1;
        string Clock(int minutes) => vnNow.AddMinutes(minutes).ToString("HH:mm");
        (await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 10_000L,
            peakWindows = new object[]
            {
                new { start = Clock(-30), end = Clock(30), days = new[] { today }, multiplier = 1.4m },
                new { start = Clock(-30), end = Clock(30), days = new[] { otherDay }, multiplier = 1.1m },
            }
        }, manager)).Status.Should().Be(HttpStatusCode.OK);

        var result = await GetAsync<DynamicScheduleData>(DynamicUrl(lot.Id));

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        (result.Data!.Active, result.Data.Multiplier, result.Data.Reason).Should().Be((true, 1.4m, "PeakHour"));
        result.Data.PeakWindows.Should().HaveCount(2);
        result.Data.TodayPeakWindows.Should().ContainSingle().Which.Multiplier.Should().Be(1.4m);
    }

    public static TheoryData<object, string> InvalidWindows => new()
    {
        { new { start = "08:00", end = "08:00", days = new[] { 1 } }, "same start and end" },
        { new { start = "25:00", end = "08:00", days = new[] { 1 } }, "bad time" },
        { new { start = "07:00", end = "09:00", days = Array.Empty<int>() }, "no day" },
        { new { start = "07:00", end = "09:00", days = new[] { 0 } }, "day out of range" },
        { new { start = "07:00", end = "09:00", days = new[] { 1, 1 } }, "duplicate day" },
        { new { start = "07:00", end = "09:00", days = new[] { 1 }, multiplier = 1.6m }, "multiplier above 1.5" },
        { new { start = "07:00", end = "09:00", days = new[] { 1 }, multiplier = 1.234m }, "more than 2 decimals" },
        { new { end = "09:00", days = new[] { 1 } }, "missing start" },
    };

    /// <summary>An invalid window is refused and no version is saved.</summary>
    /// <param name="window">The invalid window.</param>
    /// <param name="because">What is wrong with it.</param>
    [Theory]
    [MemberData(nameof(InvalidWindows))]
    public async Task InvalidWindow_Returns400_AndSavesNothing(object window, string because)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = new[] { window } }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, because);
        result.Errors.Should().NotBeNull(because);
        result.Errors!.Keys.Should().Contain(k => k.StartsWith("peakWindows", StringComparison.OrdinalIgnoreCase), because);
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);
    }

    /// <summary>Errors of a window use the camelCase JSON names, so clients can show them under the right field.</summary>
    [Fact]
    public async Task InvalidWindow_ErrorKeysUseTheJsonFieldNames()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 10_000L,
            peakWindows = new object[]
            {
                new { start = "07:00", end = "09:00", days = new[] { 1 } },
                new { start = "25:00", end = "26:00", days = Array.Empty<int>(), multiplier = 1.234m },
            }
        }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors!.Keys.Should().BeEquivalentTo(
            "peakWindows[1].start", "peakWindows[1].end", "peakWindows[1].days", "peakWindows[1].multiplier");
        result.Errors["peakWindows[1].multiplier"].Should().ContainSingle()
            .Which.Should().Be("Hệ số của khung giờ cao điểm có tối đa 2 chữ số thập phân, ví dụ 1,25.");
    }

    /// <summary>More than ten windows are refused.</summary>
    [Fact]
    public async Task MoreThanTenWindows_Returns400()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var windows = Enumerable.Range(0, 11).Select(i => new { start = $"{i:00}:00", end = $"{i:00}:30", days = new[] { 1 } }).ToArray();

        var result = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = windows }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors!.Should().ContainKey("peakWindows");
    }

    /// <summary>Another manager cannot change the schedule of a lot that is not theirs.</summary>
    [Fact]
    public async Task OnlyTheLotsManager_CanSaveASchedule()
    {
        var lot = await CreateOkAsync(NewManager());

        var result = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, peakWindows = MallSchedule }, NewManager());

        // Another manager's lot is hidden (404), like every managed-lot route
        result.Status.Should().Be(HttpStatusCode.NotFound);
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);
    }
    /// <summary>Overlapping windows are refused with the windows and the shared time named.</summary>
    [Fact]
    public async Task OverlappingWindows_Return400_NamingTheWindowsAndTheTime()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 12_000L,
            peakWindows = new object[]
            {
                new { start = "17:00", end = "19:00", days = new[] { 1, 2, 3, 4, 5 } },
                new { start = "18:00", end = "23:00", days = new[] { 5 }, multiplier = 1.3m },
            }
        }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors!["peakWindows"].Should().ContainSingle()
            .Which.Should().Be("Khung giờ 1 và khung giờ 2 trùng nhau vào thứ 6 (18:00 – 19:00). Hãy tách giờ hoặc ngày để không chồng lên nhau.");
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);
    }

    /// <summary>Two identical windows are refused.</summary>
    [Fact]
    public async Task IdenticalWindows_Return400()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var window = new { start = "07:00", end = "09:00", days = new[] { 1, 2, 3, 4, 5 } };

        var result = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 12_000L, peakWindows = new[] { window, window } }, manager);

        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors!.Should().ContainKey("peakWindows");
    }

    /// <summary>Saving the tariff already in force, in any window order, is refused and creates no version.</summary>
    [Fact]
    public async Task SavingTheSameTariff_Returns400_AndCreatesNoVersion()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        // The new lot's default tariff written as a schedule, windows in another order
        var same = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new
        {
            hourlyPrice = 10_000L,
            peakWindows = new object[]
            {
                new { start = "17:00", end = "19:00", days = new[] { 1, 2, 3, 4, 5 } },
                new { start = "07:00", end = "09:00", days = new[] { 1, 2, 3, 4, 5 } },
            }
        }, manager);
        var onlyRequired = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L }, manager);

        same.Status.Should().Be(HttpStatusCode.BadRequest, same.Body);
        same.Body.Should().Contain("PRICING_UNCHANGED");
        onlyRequired.Status.Should().Be(HttpStatusCode.BadRequest, onlyRequired.Body);
        (await Factory.WithDbAsync(db => db.LotPricingPolicies.CountAsync(p => p.ParkingLotId == lot.Id))).Should().Be(1);

        var changed = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 11_000L }, manager);
        changed.Status.Should().Be(HttpStatusCode.OK, changed.Body);
    }

    /// <summary>Scheduling a tariff identical to the one in force at that time is refused.</summary>
    [Fact]
    public async Task SchedulingTheTariffAlreadyInForceThen_Returns400()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var later = DateTime.UtcNow.AddDays(30);
        (await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 12_000L, effectiveFrom = later }, manager))
            .Status.Should().Be(HttpStatusCode.OK);

        // Same as the version scheduled before it: refused; same as today's tariff but after the change: allowed
        var duplicate = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 12_000L, effectiveFrom = later.AddDays(1) }, manager);
        var backToToday = await PutAsync<PeakScheduleData>(PricingUrl(lot.Id), new { hourlyPrice = 10_000L, effectiveFrom = later.AddDays(2) }, manager);

        duplicate.Status.Should().Be(HttpStatusCode.BadRequest, duplicate.Body);
        backToToday.Status.Should().Be(HttpStatusCode.OK, backToToday.Body);
    }
}
