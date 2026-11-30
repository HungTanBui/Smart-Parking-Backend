using FluentAssertions;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Parking.Tests.Pricing;

/// <summary>
/// Weekly peak-hour schedule: any number of windows, each with its own days (Mon…Sun) and optional multiplier.
/// A window that crosses midnight belongs to the day it starts; overlapping windows use the highest multiplier;
/// tariffs saved before the schedule existed keep their old behaviour.
/// </summary>
public class PeakWindowScheduleTests
{
    // 2026-11-09 is a Monday; 2026-11-13 Friday, 14 Saturday, 15 Sunday.
    /// <summary>Vietnam wall-clock time in November 2026 as UTC.</summary>
    /// <param name="day">Day of November 2026 (9 = Monday).</param>
    /// <param name="hour">Vietnam hour.</param>
    /// <param name="minute">Vietnam minute.</param>
    /// <returns>The same instant in UTC.</returns>
    private static DateTime Vn(int day, int hour, int minute = 0) =>
        new DateTime(2026, 11, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    /// <summary>Builds a window from "HH:mm" times.</summary>
    /// <param name="start">Start "HH:mm".</param>
    /// <param name="end">End "HH:mm".</param>
    /// <param name="days">Days the window starts on.</param>
    /// <param name="multiplier">Own multiplier, or null for the shared one.</param>
    /// <returns>The window.</returns>
    private static PeakWindow Window(string start, string end, PeakDays days, decimal? multiplier = null) =>
        new(TimeOnly.Parse(start), TimeOnly.Parse(end), days, multiplier);

    /// <summary>The shopping-mall example of the plan.</summary>
    /// <returns>Weekday mornings and evenings, weekend 10:00–22:00 x1.4 and Friday 18:00–23:00 x1.3 (overlapping on purpose).</returns>
    private static PricingTerms MallSchedule() => PricingTerms.Default with
    {
        PeakMultiplier = 1.2m,
        MaxDynamicMultiplier = 1.5m,
        PeakWindows =
        [
            Window("07:00", "09:00", PeakDays.Weekdays),
            Window("17:00", "19:00", PeakDays.Weekdays),
            Window("10:00", "22:00", PeakDays.Weekend, 1.4m),
            Window("18:00", "23:00", PeakDays.Friday, 1.3m),
        ]
    };

    /// <summary>Each window applies on its own days with its own multiplier.</summary>
    /// <param name="day">Day of November 2026.</param>
    /// <param name="hour">Vietnam hour.</param>
    /// <param name="expected">Expected multiplier, or null outside peak hours.</param>
    [Theory]
    [InlineData(9, 8, 1.2)]   // Monday morning
    [InlineData(9, 12, null)] // Monday noon
    [InlineData(9, 18, 1.2)]  // Monday evening
    [InlineData(14, 8, null)] // Saturday morning: weekday windows do not apply
    [InlineData(14, 12, 1.4)] // Saturday noon: weekend window with its own multiplier
    [InlineData(15, 21, 1.4)] // Sunday evening
    [InlineData(15, 22, null)] // Sunday 22:00: end is exclusive
    public void EachWindow_AppliesOnItsOwnDays(int day, int hour, double? expected)
    {
        DynamicPricingPolicy.PeakMultiplierAt(MallSchedule(), Vn(day, hour)).Should().Be((decimal?)expected);
    }

    /// <summary>Overlapping windows (older data) use the highest multiplier.</summary>
    [Fact]
    public void OverlappingWindows_UseTheHighestMultiplier()
    {
        // Friday 18:30 is inside both 17:00-19:00 (x1.2, shared) and 18:00-23:00 (x1.3)
        DynamicPricingPolicy.PeakMultiplierAt(MallSchedule(), Vn(13, 18, 30)).Should().Be(1.3m);
        DynamicPricingPolicy.Evaluate(MallSchedule(), Vn(13, 18, 30))
            .Should().Be(new DynamicPricingDecision(1.3m, DynamicPricingReason.PeakHour));
    }

    /// <summary>A window without its own multiplier uses the shared peak multiplier.</summary>
    [Fact]
    public void WindowWithoutItsOwnMultiplier_UsesTheSharedPeakMultiplier()
    {
        var terms = MallSchedule() with { PeakMultiplier = 1.25m };

        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(9, 8)).Should().Be(1.25m);
        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(14, 12)).Should().Be(1.4m);
    }

    /// <summary>A window crossing midnight belongs to the day it starts.</summary>
    /// <param name="day">Day of November 2026.</param>
    /// <param name="hour">Vietnam hour.</param>
    /// <param name="minute">Vietnam minute.</param>
    /// <param name="expected">Whether it is peak time.</param>
    [Theory]
    [InlineData(13, 23, 30, true)]  // Friday 23:30, inside the window that starts on Friday
    [InlineData(14, 1, 0, true)]    // Saturday 01:00 still belongs to Friday's window
    [InlineData(14, 2, 0, false)]   // end is exclusive
    [InlineData(14, 23, 30, false)] // Saturday night: the window is Friday only
    [InlineData(10, 1, 0, false)]   // Tuesday 01:00 belongs to Monday, not Friday
    public void OvernightWindow_BelongsToTheDayItStarts(int day, int hour, int minute, bool expected)
    {
        var terms = PricingTerms.Default with { PeakWindows = [Window("22:00", "02:00", PeakDays.Friday, 1.3m)] };

        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(day, hour, minute)).HasValue.Should().Be(expected);
        DynamicPricingPolicy.Evaluate(terms, Vn(day, hour, minute)).Reason
            .Should().Be(expected ? DynamicPricingReason.PeakHour : DynamicPricingReason.None);
    }

    /// <summary>The peak multiplier is capped by the lot's maximum.</summary>
    [Fact]
    public void Peak_IsCapped()
    {
        var terms = MallSchedule() with { MaxDynamicMultiplier = 1.35m };

        // Saturday noon: weekend window x1.4, capped at 1.35
        DynamicPricingPolicy.Evaluate(terms, Vn(14, 12))
            .Should().Be(new DynamicPricingDecision(1.35m, DynamicPricingReason.PeakHour));
        // Monday 08:00: x1.2 stays under the cap
        DynamicPricingPolicy.Evaluate(terms, Vn(9, 8)).Multiplier.Should().Be(1.2m);
    }

    /// <summary>An empty schedule never raises the price for peak hours.</summary>
    [Fact]
    public void EmptySchedule_MeansNoPeakHours()
    {
        var terms = PricingTerms.Default with { PeakWindows = [] };

        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(9, 8)).Should().BeNull();
        DynamicPricingPolicy.Evaluate(terms, Vn(9, 8)).Should().Be(DynamicPricingDecision.Standard);
    }

    /// <summary>A window with multiplier 1.0 does not raise the price.</summary>
    [Fact]
    public void WindowWithMultiplier1_DoesNotRaiseThePrice()
    {
        var terms = PricingTerms.Default with { PeakWindows = [Window("07:00", "09:00", PeakDays.All, 1.0m)] };

        DynamicPricingPolicy.Evaluate(terms, Vn(9, 8)).Should().Be(DynamicPricingDecision.Standard);
    }

    /// <summary>A window that starts and ends at the same time never matches.</summary>
    [Fact]
    public void WindowThatStartsAndEndsAtTheSameTime_NeverMatches()
    {
        var terms = PricingTerms.Default with { PeakWindows = [Window("08:00", "08:00", PeakDays.All)] };

        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(9, 8)).Should().BeNull();
    }

    /// <summary>
    /// The default tariff keeps the two-window behaviour; its schedule is now stored instead of derived from the
    /// legacy fields (single-source change), with the same peak hours.
    /// </summary>
    /// <param name="day">Day of November 2026.</param>
    /// <param name="hour">Vietnam hour.</param>
    /// <param name="expected">Whether it is peak time.</param>
    [Theory]
    [InlineData(9, 8, true)]
    [InlineData(9, 18, true)]
    [InlineData(14, 8, false)]
    public void DefaultTariff_KeepsTheTwoWindowBehaviour(int day, int hour, bool expected)
    {
        PricingTerms.Default.PeakWindows.Should().Equal(PricingTerms.Default.LegacyWindows());
        DynamicPricingPolicy.PeakMultiplierAt(PricingTerms.Default, Vn(day, hour)).HasValue.Should().Be(expected);
    }

    /// <summary>The legacy fields convert to the schedule they stand for (what the data migration wrote).</summary>
    [Fact]
    public void LegacyFields_ConvertToTheirTwoWindowSchedule()
    {
        PricingTerms.Default.EffectivePeakWindows.Should().Equal(
            Window("07:00", "09:00", PeakDays.Weekdays),
            Window("17:00", "19:00", PeakDays.Weekdays));

        (PricingTerms.Default with { SecondPeakStart = null, SecondPeakEnd = null, PeakWeekdaysOnly = false })
            .LegacyWindows().Should().Equal(Window("07:00", "09:00", PeakDays.All));
    }

    /// <summary>ISO day numbers convert to day flags and back.</summary>
    /// <param name="isoDays">ISO days.</param>
    /// <param name="expected">Matching flags.</param>
    [Theory]
    [InlineData(new[] { 1, 2, 3, 4, 5 }, PeakDays.Weekdays)]
    [InlineData(new[] { 6, 7 }, PeakDays.Weekend)]
    [InlineData(new[] { 7, 1 }, PeakDays.Sunday | PeakDays.Monday)]
    public void IsoDays_RoundTrip(int[] isoDays, PeakDays expected)
    {
        PeakWindow.FromIsoDays(isoDays).Should().Be(expected);
        PeakWindow.ToIsoDays(expected).Should().BeEquivalentTo(isoDays);
    }

    /// <summary>The legacy columns summarise the first two windows.</summary>
    [Fact]
    public void SummaryColumns_DescribeTheFirstTwoWindows()
    {
        var summary = MallSchedule().WithLegacySummary();

        (summary.PeakStart, summary.PeakEnd, summary.SecondPeakStart, summary.SecondPeakEnd)
            .Should().Be((new TimeOnly(7, 0), new TimeOnly(9, 0), (TimeOnly?)new TimeOnly(17, 0), (TimeOnly?)new TimeOnly(19, 0)));
        summary.PeakWeekdaysOnly.Should().BeFalse("the weekend window is not weekdays-only");

        var weekdaysOnly = (PricingTerms.Default with { PeakWindows = [Window("06:00", "08:00", PeakDays.Weekdays)] }).WithLegacySummary();
        (weekdaysOnly.PeakStart, weekdaysOnly.SecondPeakStart, weekdaysOnly.PeakWeekdaysOnly)
            .Should().Be((new TimeOnly(6, 0), (TimeOnly?)null, true));
    }
    /// <summary>Overlapping windows are found with the day and the shared time.</summary>
    /// <param name="s1">Start of window 1.</param>
    /// <param name="e1">End of window 1.</param>
    /// <param name="d1">Days of window 1 (flags).</param>
    /// <param name="s2">Start of window 2.</param>
    /// <param name="e2">End of window 2.</param>
    /// <param name="d2">Days of window 2 (flags).</param>
    /// <param name="day">Expected ISO day.</param>
    /// <param name="from">Expected start.</param>
    /// <param name="to">Expected end.</param>
    [Theory]
    [InlineData("07:00", "09:00", 1, "08:00", "10:00", 1, 1, "08:00", "09:00")]   // same day, partial
    [InlineData("07:00", "09:00", 31, "07:00", "09:00", 31, 1, "07:00", "09:00")] // identical (Mon-Fri)
    [InlineData("22:00", "02:00", 16, "01:00", "03:00", 32, 6, "01:00", "02:00")] // Friday night spills into Saturday
    [InlineData("23:00", "01:00", 64, "00:30", "02:00", 1, 1, "00:30", "01:00")]  // Sunday night wraps to Monday
    public void FindOverlap_ReportsTheSharedTime(string s1, string e1, int d1, string s2, string e2, int d2, int day, string from, string to)
    {
        var overlap = PeakWindow.FindOverlap([Window(s1, e1, (PeakDays)d1), Window(s2, e2, (PeakDays)d2)]);

        overlap.Should().Be(new PeakWindowOverlap(0, 1, day, TimeOnly.Parse(from), TimeOnly.Parse(to)));
    }

    /// <summary>Windows that only touch or fall on other days do not overlap.</summary>
    /// <param name="s1">Start of window 1.</param>
    /// <param name="e1">End of window 1.</param>
    /// <param name="d1">Days of window 1 (flags).</param>
    /// <param name="s2">Start of window 2.</param>
    /// <param name="e2">End of window 2.</param>
    /// <param name="d2">Days of window 2 (flags).</param>
    [Theory]
    [InlineData("17:00", "19:00", 31, "19:00", "23:00", 16)] // touching, not overlapping
    [InlineData("07:00", "09:00", 31, "07:00", "09:00", 96)] // same hours, different days
    [InlineData("22:00", "02:00", 16, "01:00", "03:00", 16)] // Friday 01:00 is Thursday night's, not Friday night's
    public void FindOverlap_AllowsWindowsThatDoNotShareTime(string s1, string e1, int d1, string s2, string e2, int d2)
    {
        PeakWindow.FindOverlap([Window(s1, e1, (PeakDays)d1), Window(s2, e2, (PeakDays)d2)]).Should().BeNull();
    }

    /// <summary>Tariff comparison ignores window order and the legacy form, but not real changes.</summary>
    [Fact]
    public void HasSameTariffAs_IgnoresWindowOrderAndLegacyForm()
    {
        var schedule = PricingTerms.Default with
        {
            PeakWindows = [Window("17:00", "19:00", PeakDays.Weekdays), Window("07:00", "09:00", PeakDays.Weekdays)]
        };

        schedule.HasSameTariffAs(PricingTerms.Default).Should().BeTrue("it is the default two-window tariff written as a schedule");
        (schedule with { HourlyPrice = 12_000 }).HasSameTariffAs(PricingTerms.Default).Should().BeFalse();
        (schedule with { PeakWindows = [Window("07:00", "09:00", PeakDays.Weekdays)] }).HasSameTariffAs(PricingTerms.Default).Should().BeFalse();
        (schedule with { PeakWindows = [Window("07:00", "09:00", PeakDays.Weekdays, 1.3m), Window("17:00", "19:00", PeakDays.Weekdays)] })
            .HasSameTariffAs(schedule).Should().BeFalse("a window multiplier changed");
    }

    /// <summary>
    /// Today's windows include last night's window still running after midnight (it belongs to the day it started),
    /// but not once it is over.
    /// </summary>
    [Fact]
    public void WindowsForDayOf_IncludesLastNightsWindowWhileItRuns()
    {
        var terms = PricingTerms.Default with
        {
            PeakWindows = [Window("22:00", "02:00", PeakDays.Friday), Window("10:00", "22:00", PeakDays.Weekend, 1.4m)]
        };

        // Saturday 01:00: Friday's window is running, and Saturday's own window is later today
        DynamicPricingPolicy.WindowsForDayOf(terms, Vn(14, 1)).Should().Equal(terms.PeakWindows);
        // Saturday 03:00: Friday's window is over
        DynamicPricingPolicy.WindowsForDayOf(terms, Vn(14, 3)).Should().Equal(terms.PeakWindows[1]);
        // Friday 12:00: Friday's window starts tonight
        DynamicPricingPolicy.WindowsForDayOf(terms, Vn(13, 12)).Should().Equal(terms.PeakWindows[0]);
    }

    /// <summary>Only a schedule the two legacy fields can fully describe may be edited by a client that knows only those.</summary>
    [Fact]
    public void LegacyFieldsDescribeSchedule_OnlyForTwoWindowsWithTheSharedMultiplierOnTheSameDays()
    {
        var twoWeekday = (PricingTerms.Default with
        {
            PeakWindows = [Window("17:00", "19:00", PeakDays.Weekdays), Window("07:00", "09:00", PeakDays.Weekdays)]
        }).WithLegacySummary();

        PricingTerms.Default.LegacyFieldsDescribeSchedule().Should().BeTrue("the default schedule is its legacy summary");
        twoWeekday.LegacyFieldsDescribeSchedule().Should().BeTrue("the order the windows were entered does not matter");
        MallSchedule().WithLegacySummary().LegacyFieldsDescribeSchedule().Should().BeFalse("weekend windows and own multipliers");
        (twoWeekday with { PeakWindows = [Window("07:00", "09:00", PeakDays.Weekdays, 1.3m)] }).WithLegacySummary()
            .LegacyFieldsDescribeSchedule().Should().BeFalse("own multiplier");
        (twoWeekday with { PeakWindows = [Window("07:00", "09:00", PeakDays.Monday)] }).WithLegacySummary()
            .LegacyFieldsDescribeSchedule().Should().BeFalse("Monday only is neither weekdays nor every day");
        (twoWeekday with { PeakWindows = [] }).WithLegacySummary().LegacyFieldsDescribeSchedule().Should().BeFalse("no peak hours");
    }

    /// <summary>Legacy peak fields are compared field by field, whatever the weekly schedule.</summary>
    [Fact]
    public void HasSameLegacyPeakAs_ComparesOnlyTheLegacyFields()
    {
        var summary = MallSchedule().WithLegacySummary();

        (summary with { PeakWindows = [] }).HasSameLegacyPeakAs(summary).Should().BeTrue();
        (summary with { HourlyPrice = 99_000 }).HasSameLegacyPeakAs(summary).Should().BeTrue();
        (summary with { PeakStart = TimeOnly.Parse("06:00") }).HasSameLegacyPeakAs(summary).Should().BeFalse();
        (summary with { PeakWeekdaysOnly = !summary.PeakWeekdaysOnly }).HasSameLegacyPeakAs(summary).Should().BeFalse();
    }
}
