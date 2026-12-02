using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Tests.Pricing;

/// <summary>
/// Locks the peak-hour behaviour of tariffs saved with only the legacy two-window fields, so storing their schedule as
/// <see cref="PricingTerms.PeakWindows"/> (one source of truth) changes no price. The oracle below is the legacy rule
/// copied verbatim: the weekdays flag is checked on the calendar day of the entry time.
/// </summary>
public class PeakScheduleSingleSourceTests
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>Monday 23/11/2026 00:00 Vietnam time, as UTC.</summary>
    private static readonly DateTime GridStartUtc = new(2026, 11, 22, 17, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Legacy tariffs worth checking: one or two windows, weekdays or every day, empty windows, and windows crossing
    /// midnight. Each row: first start, first end, second start (or null), second end (or null), weekdays only.
    /// </summary>
    public static TheoryData<string, string, string?, string?, bool> ConvertibleLegacyTariffs => new()
    {
        { "07:00", "09:00", "17:00", "19:00", true },   // the default tariff
        { "07:00", "09:00", "17:00", "19:00", false },
        { "07:00", "09:00", null, null, true },
        { "07:00", "09:00", null, null, false },
        { "06:30", "08:45", "16:15", "18:30", true },
        { "00:00", "00:00", null, null, true },         // "no peak hours" summary: never matches
        { "00:00", "00:00", "17:00", "19:00", false },
        { "22:00", "02:00", null, null, false },        // crossing midnight every day
        { "07:00", "09:00", "23:00", "01:00", false },
        { "00:00", "06:00", "18:00", "00:00", true },   // touching midnight without crossing it
    };

    /// <summary>
    /// The only legacy shape the weekly schedule cannot reproduce: a window crossing midnight on weekdays only.
    /// </summary>
    public static TheoryData<string, string, string?, string?, bool> NonConvertibleLegacyTariffs => new()
    {
        { "22:00", "02:00", null, null, true },
        { "07:00", "09:00", "23:00", "01:00", true },
    };

    /// <summary>
    /// The schedule equivalent of the legacy fields, written the same way as the data migration: the first window,
    /// the second one when both ends are set, all on weekdays or all every day, with the shared multiplier.
    /// </summary>
    /// <param name="t">Tariff carrying the legacy fields.</param>
    /// <returns>One or two windows.</returns>
    private static IReadOnlyList<PeakWindow> ScheduleOf(PricingTerms t)
    {
        var days = t.PeakWeekdaysOnly ? PeakDays.Weekdays : PeakDays.All;
        var windows = new List<PeakWindow> { new(t.PeakStart, t.PeakEnd, days) };
        if (t.SecondPeakStart is { } start && t.SecondPeakEnd is { } end)
        {
            windows.Add(new PeakWindow(start, end, days));
        }

        return windows;
    }

    /// <summary>Default tariff with the given legacy peak fields and a schedule equivalent to them.</summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    /// <returns>The tariff with its schedule.</returns>
    private static PricingTerms Tariff(string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        var legacy = PricingTerms.Default with
        {
            PeakStart = TimeOnly.Parse(start),
            PeakEnd = TimeOnly.Parse(end),
            SecondPeakStart = secondStart is null ? null : TimeOnly.Parse(secondStart),
            SecondPeakEnd = secondEnd is null ? null : TimeOnly.Parse(secondEnd),
            PeakWeekdaysOnly = weekdaysOnly,
            PeakMultiplier = 1.2m,
            MaxDynamicMultiplier = 1.5m
        };
        return legacy with { PeakWindows = ScheduleOf(legacy) };
    }

    /// <summary>
    /// The legacy peak rule, copied from the code that evaluated tariffs without a weekly schedule: outside weekdays
    /// when the flag is set nothing matches; otherwise the Vietnam wall-clock time must be in one of the two windows.
    /// </summary>
    /// <param name="t">Tariff carrying the legacy fields.</param>
    /// <param name="atUtc">Entry time in UTC.</param>
    /// <returns>The decision the legacy rule makes.</returns>
    private static DynamicPricingDecision LegacyOracle(PricingTerms t, DateTime atUtc)
    {
        var local = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc) + VietnamOffset;
        var weekendBlocked = t.PeakWeekdaysOnly && local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var inPeak = !weekendBlocked
            && (DynamicPricingPolicy.IsInPeakWindow(t.PeakStart, t.PeakEnd, atUtc)
                || (t.SecondPeakStart is { } s && t.SecondPeakEnd is { } e && DynamicPricingPolicy.IsInPeakWindow(s, e, atUtc)));
        var multiplier = Math.Min(inPeak ? t.PeakMultiplier : 1.0m, t.MaxDynamicMultiplier);
        return multiplier <= 1.0m ? DynamicPricingDecision.Standard : new DynamicPricingDecision(multiplier, DynamicPricingReason.PeakHour);
    }

    /// <summary>Every 15 minutes over two weeks, plus the minute before each quarter hour (window ends are exclusive).</summary>
    /// <returns>The UTC instants to compare.</returns>
    private static IEnumerable<DateTime> Grid()
    {
        for (var i = 0; i < 14 * 24 * 4; i++)
        {
            var at = GridStartUtc.AddMinutes(15 * i);
            yield return at;
            yield return at.AddMinutes(-1);
        }
    }

    /// <summary>
    /// A convertible legacy tariff stored as a weekly schedule gets exactly the legacy decision at every instant of two
    /// weeks, weekends and midnight included.
    /// </summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    [Theory]
    [MemberData(nameof(ConvertibleLegacyTariffs))]
    public void ScheduleFromLegacyFields_PricesLikeTheLegacyRule_AtEveryInstant(
        string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        var tariff = Tariff(start, end, secondStart, secondEnd, weekdaysOnly);

        foreach (var at in Grid())
        {
            DynamicPricingPolicy.Evaluate(tariff, at).Should().Be(LegacyOracle(tariff, at), "at {0:u}", at);
        }
    }

    /// <summary>
    /// Why the migration refuses these rows: a weekdays-only window crossing midnight is priced differently once
    /// stored as a schedule (the schedule checks the day the window starts, the legacy rule the entry day).
    /// </summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    [Theory]
    [MemberData(nameof(NonConvertibleLegacyTariffs))]
    public void WeekdaysOnlyWindowCrossingMidnight_IsPricedDifferentlyAsSchedule(
        string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        var tariff = Tariff(start, end, secondStart, secondEnd, weekdaysOnly);

        Grid().Any(at => DynamicPricingPolicy.Evaluate(tariff, at) != LegacyOracle(tariff, at)).Should().BeTrue();
    }

    /// <summary>The guard used by the API (and mirrored by the migration SQL) accepts every convertible shape.</summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    [Theory]
    [MemberData(nameof(ConvertibleLegacyTariffs))]
    [InlineData("07:00", "09:00", "17:00", null, true)] // half-set second window: ignored by both rules
    public void LegacyWindowsPriceExactly_IsTrue_ForConvertibleShapes(
        string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        Tariff(start, end, secondStart, secondEnd, weekdaysOnly).LegacyWindowsPriceExactly().Should().BeTrue();
    }

    /// <summary>The guard refuses exactly the shapes whose price would change.</summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    [Theory]
    [MemberData(nameof(NonConvertibleLegacyTariffs))]
    public void LegacyWindowsPriceExactly_IsFalse_ForWeekdaysOnlyWindowsPastMidnight(
        string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        Tariff(start, end, secondStart, secondEnd, weekdaysOnly).LegacyWindowsPriceExactly().Should().BeFalse();
    }

    /// <summary>The default tariff's schedule is exactly its two legacy windows, so new lots keep the same prices.</summary>
    [Fact]
    public void DefaultTariff_ScheduleMatchesItsLegacyFields()
    {
        var d = PricingTerms.Default;

        d.EffectivePeakWindows.Should().Equal(ScheduleOf(d));
        foreach (var at in Grid())
        {
            DynamicPricingPolicy.Evaluate(d, at).Should().Be(LegacyOracle(d, at), "at {0:u}", at);
        }
    }

    /// <summary>
    /// What Booking and Session receive over gRPC for a convertible tariff is the schedule built from the legacy fields.
    /// </summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    [Theory]
    [MemberData(nameof(ConvertibleLegacyTariffs))]
    public void GrpcProjection_OfScheduleFromLegacyFields_IsTheLegacyWindows(
        string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        var tariff = Tariff(start, end, secondStart, secondEnd, weekdaysOnly);
        var days = PeakWindow.ToIsoDays(weekdaysOnly ? PeakDays.Weekdays : PeakDays.All);
        var expected = ScheduleOf(tariff)
            .Where(w => w.Start != w.End)
            .Select(w => (w.Start, w.End, days, Multiplier: 1.2m))
            .ToList();

        var projected = PeakWindowProjection.ToMessages(tariff);

        projected.Select(w => (w.Start, w.End, w.IsoDays.ToList(), w.Multiplier))
            .Should().BeEquivalentTo(expected.Select(w => (w.Start, w.End, w.days.ToList(), w.Multiplier)), o => o.WithStrictOrdering());
    }

    /// <summary>
    /// The compatibility helpers say the same about a convertible tariff stored as a schedule as they said about the
    /// legacy fields: the summary is the legacy fields themselves, and old clients can still edit it.
    /// </summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Legacy weekdays flag.</param>
    [Theory]
    [MemberData(nameof(ConvertibleLegacyTariffs))]
    public void CompatibilityHelpers_OfScheduleFromLegacyFields_MatchTheLegacyFields(
        string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly)
    {
        var tariff = Tariff(start, end, secondStart, secondEnd, weekdaysOnly);

        var summary = tariff.WithLegacySummary();

        summary.HasSameLegacyPeakAs(tariff).Should().BeTrue();
        tariff.LegacyFieldsDescribeSchedule().Should().BeTrue();
        tariff.HasSameTariffAs(summary).Should().BeTrue();
    }
}
