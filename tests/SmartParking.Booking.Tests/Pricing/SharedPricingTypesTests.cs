using System.Globalization;
using FluentAssertions;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Booking.Tests.Pricing;

/// <summary>
/// Tests of the small types of <c>SmartParking.Shared.Pricing</c>: window parsing, the JSON snapshot form, labels,
/// duration text and the defaults.
/// </summary>
public class SharedPricingTypesTests
{
    /// <summary>A valid window is parsed with its fields.</summary>
    [Fact]
    public void TryParse_ValidWindow_ReturnsSpec()
    {
        var ok = PeakWindowSpec.TryParse("17:00", "19:00", [5, 1, 3], 1.2, out var spec);

        ok.Should().BeTrue();
        spec!.Start.Should().Be(new TimeOnly(17, 0));
        spec.End.Should().Be(new TimeOnly(19, 0));
        spec.IsoDays.Should().Equal(1, 3, 5);
        spec.Multiplier.Should().Be(1.2m);
        spec.CrossesMidnight.Should().BeFalse();
        spec.IsEmpty.Should().BeFalse();
    }

    /// <summary>Invalid ISO days are ignored, duplicates collapsed, 7 is Sunday.</summary>
    [Fact]
    public void TryParse_IgnoresInvalidDaysAndDuplicates()
    {
        PeakWindowSpec.TryParse("22:00", "02:00", [0, 1, 1, 8, 7], 1.1, out var spec).Should().BeTrue();

        spec!.IsoDays.Should().Equal(1, 7);
        spec.Days.Should().BeEquivalentTo([DayOfWeek.Monday, DayOfWeek.Sunday]);
        spec.CrossesMidnight.Should().BeTrue();
    }

    /// <summary>Start equal to end is an empty window.</summary>
    [Fact]
    public void TryParse_StartEqualsEnd_IsEmpty()
    {
        PeakWindowSpec.TryParse("10:00", "10:00", [1], 1.2, out var spec).Should().BeTrue();

        spec!.IsEmpty.Should().BeTrue();
    }

    /// <summary>Bad times, no valid day or a non-finite multiplier are rejected.</summary>
    /// <param name="start">Start text.</param>
    /// <param name="end">End text.</param>
    /// <param name="day">One ISO day.</param>
    /// <param name="multiplier">Multiplier.</param>
    [Theory]
    [InlineData("7pm", "19:00", 1, 1.2)]
    [InlineData("17:00", "25:00", 1, 1.2)]
    [InlineData(null, "19:00", 1, 1.2)]
    [InlineData("17:00", "19:00", 0, 1.2)]
    [InlineData("17:00", "19:00", 8, 1.2)]
    [InlineData("17:00", "19:00", 1, double.NaN)]
    [InlineData("17:00", "19:00", 1, double.PositiveInfinity)]
    public void TryParse_Invalid_ReturnsFalse(string? start, string? end, int day, double multiplier)
    {
        PeakWindowSpec.TryParse(start, end, [day], multiplier, out var spec).Should().BeFalse();

        spec.Should().BeNull();
    }

    /// <summary>The snapshot JSON has the documented shape.</summary>
    [Fact]
    public void Json_Serialize_UsesTheContractShape()
    {
        var json = PeakWindowJson.Serialize([K1]);

        json.Should().Be("[{\"start\":\"17:00\",\"end\":\"19:00\",\"days\":[1,2,3,4,5],\"multiplier\":1.2}]");
        PeakWindowJson.Serialize([]).Should().Be("[]");
    }

    /// <summary>Serialize then Deserialize keeps every field, whatever the thread culture.</summary>
    [Fact]
    public void Json_RoundTrip_IsCultureInvariant()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("vi-VN");
            var windows = new[] { K1, Window("22:00", "02:00", [6, 7], 1.25m) };

            var json = PeakWindowJson.Serialize(windows);
            var back = PeakWindowJson.Deserialize(json);

            json.Should().Contain("1.25").And.NotContain("1,25");
            back.Should().HaveCount(2);
            back[1].Start.Should().Be(new TimeOnly(22, 0));
            back[1].End.Should().Be(new TimeOnly(2, 0));
            back[1].IsoDays.Should().Equal(6, 7);
            back[1].Multiplier.Should().Be(1.25m);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Unreadable text gives an empty list and invalid items are skipped; never throws.</summary>
    /// <param name="json">Stored text.</param>
    /// <param name="expectedCount">Windows that survive.</param>
    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("not json", 0)]
    [InlineData("{}", 0)]
    [InlineData("[{\"start\":\"bad\",\"end\":\"19:00\",\"days\":[1],\"multiplier\":1.2},{\"start\":\"17:00\",\"end\":\"19:00\",\"days\":[1],\"multiplier\":1.2}]", 1)]
    public void Json_Deserialize_NeverThrows(string? json, int expectedCount)
    {
        var result = PeakWindowJson.Deserialize(json);

        result.Should().HaveCount(expectedCount);
    }

    /// <summary>Duration text is "HHh MMm".</summary>
    /// <param name="minutes">Raw minutes.</param>
    /// <param name="expected">Text.</param>
    [Theory]
    [InlineData(165, "02h 45m")]
    [InlineData(0, "00h 00m")]
    [InlineData(1, "00h 01m")]
    [InlineData(1560, "26h 00m")]
    public void FormatDuration_Examples(int minutes, string expected)
    {
        SegmentedFeeCalculator.FormatDuration(minutes).Should().Be(expected);
    }

    /// <summary>The default tariff is the SRS 3.5.1 one with grace on.</summary>
    [Fact]
    public void TariffSpec_Default_IsTheSrsTariff()
    {
        var t = TariffSpec.Default;

        (t.GraceEnabled, t.GraceMinutes, t.RoundingMinutes, t.FirstBlockMinutes, t.FirstBlockPrice, t.HourlyPrice).Should()
            .Be((true, 15, 15, 90, 30_000L, 10_000L));
        (t.ExtendedBlockMinutes, t.ExtendedBlockPrice, t.OvernightFee, t.OvernightStart, t.OvernightEnd).Should()
            .Be((720, 75_000L, 50_000L, new TimeOnly(22, 0), new TimeOnly(6, 0)));
        SegmentedFeeCalculator.AbsoluteMaxMultiplier.Should().Be(1.5m);
    }

    /// <summary>The zero breakdown has every number 0 and empty lists.</summary>
    [Fact]
    public void FeeBreakdown_Zero_IsAllZero()
    {
        var z = FeeBreakdown.Zero;

        (z.RawMinutes, z.BilledMinutes, z.BaseTimeFee, z.PeakSurcharge, z.PeakMinutes, z.OvernightPeriods, z.OvernightFee, z.Total, z.TimeFee)
            .Should().Be((0, 0, 0L, 0L, 0, 0, 0L, 0L, 0L));
        z.GraceApplied.Should().BeFalse();
        z.Blocks.Should().BeEmpty();
        z.PeakLines.Should().BeEmpty();
        z.SurchargeBlocks.Should().BeEmpty();
    }

    /// <summary>Labels use the day and date of the occurrence's START in Vietnam time.</summary>
    /// <param name="startDay">Day of the first attributed minute (Vietnam).</param>
    /// <param name="startHour">Hour of the first attributed minute.</param>
    /// <param name="scheduleStart">Window start.</param>
    /// <param name="scheduleEnd">Window end.</param>
    /// <param name="expected">Expected label.</param>
    [Theory]
    [InlineData(23, 17, "17:00", "19:00", "Giờ cao điểm 17:00–19:00 (T2 23/11)")]
    [InlineData(24, 7, "07:00", "09:00", "Giờ cao điểm 07:00–09:00 (T3 24/11)")]
    [InlineData(25, 17, "17:00", "19:00", "Giờ cao điểm 17:00–19:00 (T4 25/11)")]
    [InlineData(26, 17, "17:00", "19:00", "Giờ cao điểm 17:00–19:00 (T5 26/11)")]
    [InlineData(20, 17, "17:00", "19:00", "Giờ cao điểm 17:00–19:00 (T6 20/11)")]
    [InlineData(21, 17, "17:00", "19:00", "Giờ cao điểm 17:00–19:00 (T7 21/11)")]
    [InlineData(22, 17, "17:00", "19:00", "Giờ cao điểm 17:00–19:00 (CN 22/11)")]
    [InlineData(26, 1, "22:00", "02:00", "Giờ cao điểm 22:00–02:00 (T4 25/11)")]
    public void Label_Peak_UsesTheOccurrenceStartDay(int startDay, int startHour, string scheduleStart, string scheduleEnd, string expected)
    {
        var line = new PeakLine(
            PeakLineKind.Peak, Vn(startDay, startHour, 0), Vn(startDay, startHour, 0).AddMinutes(60),
            TimeOnly.ParseExact(scheduleStart, "HH:mm", CultureInfo.InvariantCulture),
            TimeOnly.ParseExact(scheduleEnd, "HH:mm", CultureInfo.InvariantCulture), 60, 1.2m, 1000);

        PeakLineLabels.Vietnamese(line).Should().Be(expected);
    }

    /// <summary>A line without configured window times gets the generic peak label.</summary>
    [Fact]
    public void Label_WithoutSchedule_IsGenericPeak()
    {
        var line = new PeakLine(PeakLineKind.Peak, Vn(23, 17, 0), Vn(23, 18, 0), null, null, 60, 1.2m, 1000);

        PeakLineLabels.Vietnamese(line).Should().Be("Giờ cao điểm");
    }
}
