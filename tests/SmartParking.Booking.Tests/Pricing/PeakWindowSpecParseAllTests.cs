using FluentAssertions;
using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Tests.Pricing;

/// <summary>
/// Tests of <see cref="PeakWindowSpec.ParseAll"/>, the schedule reader shared by the Booking and Session gateways.
/// </summary>
public class PeakWindowSpecParseAllTests
{
    /// <summary>
    /// Builds one raw window in the gRPC form.
    /// </summary>
    /// <param name="start">Start, "HH:mm".</param>
    /// <param name="end">End, "HH:mm".</param>
    /// <param name="multiplier">Multiplier.</param>
    /// <param name="isoDays">ISO days.</param>
    /// <returns>The raw window.</returns>
    private static (string Start, string End, IEnumerable<int> IsoDays, double Multiplier) Raw(
        string start, string end, double multiplier, params int[] isoDays) => (start, end, isoDays, multiplier);

    /// <summary>Unusable windows are skipped with one callback each, the rest kept in order (multiplier 0 kept as is).</summary>
    [Fact]
    public void ParseAll_SkipsUnusableWindows_KeepsOrder_AndReportsEach()
    {
        var reasons = new List<string>();

        var result = PeakWindowSpec.ParseAll(
            [
                Raw("17:00", "19:00", 1.2, 1),
                Raw("7pm", "19:00", 1.2, 1),
                Raw("17:00", "19:00", 1.2),
                Raw("17:00", "19:00", double.NaN, 1),
                Raw("07:00", "09:00", 0, 6, 7),
            ],
            reasons.Add);

        result.Select(w => w.Start).Should().Equal(new TimeOnly(17, 0), new TimeOnly(7, 0));
        result[1].Multiplier.Should().Be(0m);
        result[1].IsoDays.Should().Equal(6, 7);
        reasons.Should().HaveCount(3);
    }

    /// <summary>More than the allowed number of usable windows: the first ten are kept and the drop is reported once.</summary>
    [Fact]
    public void ParseAll_MoreThanMaxWindows_KeepsTheFirstTen()
    {
        var reasons = new List<string>();
        var raw = Enumerable.Range(0, 12).Select(h => Raw($"{h:00}:00", $"{h:00}:30", 1.1, 1)).ToList();

        var result = PeakWindowSpec.ParseAll(raw, reasons.Add);

        PeakWindowJson.MaxWindows.Should().Be(10);
        result.Should().HaveCount(PeakWindowJson.MaxWindows);
        result[^1].Start.Should().Be(new TimeOnly(9, 0));
        reasons.Should().ContainSingle();
    }

    /// <summary>Invalid windows do not count toward the limit.</summary>
    [Fact]
    public void ParseAll_InvalidWindows_DoNotCountTowardTheLimit()
    {
        var raw = new List<(string Start, string End, IEnumerable<int> IsoDays, double Multiplier)> { Raw("bad", "09:00", 1.1, 1) };
        raw.AddRange(Enumerable.Range(0, 10).Select(h => Raw($"{h:00}:00", $"{h:00}:30", 1.1, 1)));

        PeakWindowSpec.ParseAll(raw).Should().HaveCount(10);
    }

    /// <summary>No schedule (older Parking) gives an empty list, and a missing callback is fine.</summary>
    [Fact]
    public void ParseAll_NullInput_ReturnsEmpty()
    {
        PeakWindowSpec.ParseAll(null).Should().BeEmpty();
        PeakWindowSpec.ParseAll([Raw(null!, "09:00", 1.1, 1)]).Should().BeEmpty();
    }
}
