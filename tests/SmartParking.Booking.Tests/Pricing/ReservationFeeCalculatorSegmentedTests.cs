using FluentAssertions;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Booking.Tests.Pricing;

/// <summary>
/// The Booking calculator is a thin layer over <see cref="SegmentedFeeCalculator"/> (no grace, nearly-full 1.0): it must
/// give the contract table numbers, and the same totals as the Session column for the same stay.
/// </summary>
public class ReservationFeeCalculatorSegmentedTests
{
    /// <summary>
    /// Builds Booking pricing terms from a table row.
    /// </summary>
    /// <param name="c">The row.</param>
    /// <returns>The terms with the row's tariff, windows and cap.</returns>
    private static PricingTerms TermsOf(SegmentedCase c) =>
        PricingTerms.Default with
        {
            RoundingMinutes = c.Tariff.RoundingMinutes,
            FirstBlockMinutes = c.Tariff.FirstBlockMinutes,
            FirstBlockPrice = c.Tariff.FirstBlockPrice,
            HourlyPrice = c.Tariff.HourlyPrice,
            ExtendedBlockMinutes = c.Tariff.ExtendedBlockMinutes,
            ExtendedBlockPrice = c.Tariff.ExtendedBlockPrice,
            OvernightFee = c.Tariff.OvernightFee,
            PeakWindows = c.Windows,
            MaxDynamicMultiplier = c.MaxMultiplier
        };

    /// <summary>Total, surcharge, minutes and lines of every booking-column row.</summary>
    /// <param name="id">Row id.</param>
    [Theory]
    [MemberData(nameof(SegmentedPricingCases.BookingRowIds), MemberType = typeof(SegmentedPricingCases))]
    public void CalculateDetailed_MatchesContractTable(string id)
    {
        var c = Get(id);

        var fee = ReservationFeeCalculator.CalculateDetailed(c.EntryUtc, c.ExitUtc, TermsOf(c));

        fee.Total.Should().Be(c.ExpectedTotal);
        fee.BaseTimeFee.Should().Be(c.ExpectedBase);
        fee.PeakSurcharge.Should().Be(c.ExpectedSurcharge);
        fee.OvernightFee.Should().Be(c.ExpectedOvernightFee);
        fee.PeakMinutes.Should().Be(c.ExpectedLines.Where(l => l.Kind == PeakLineKind.Peak).Sum(l => l.Minutes));
        fee.PeakLines.Select(l => l.Amount).Should().Equal(c.ExpectedLines.Select(l => l.Amount));
        fee.GraceApplied.Should().BeFalse();
    }

    /// <summary>A booking never gets the grace: ten minutes cost the first block.</summary>
    [Fact]
    public void Calculate_ShortBooking_HasNoGrace()
    {
        var start = Vn(23, 10, 0);

        var fee = ReservationFeeCalculator.CalculateDetailed(start, start.AddMinutes(10), PricingTerms.Default);

        fee.Total.Should().Be(30_000);
    }

    /// <summary>An end that is not after the start costs nothing (contract 1.3).</summary>
    [Fact]
    public void Calculate_EndNotAfterStart_IsZero()
    {
        var start = Vn(23, 10, 0);

        var fee = ReservationFeeCalculator.CalculateDetailed(start, start.AddHours(-1), PricingTerms.Default);

        (fee.RawMinutes, fee.Total).Should().Be((0, 0L));
    }

    /// <summary>Q7: a free lot stays free for bookings, prices of 0 are not replaced by the defaults.</summary>
    [Fact]
    public void Calculate_FreeLot_StaysFree()
    {
        var c = Get("9");

        var fee = ReservationFeeCalculator.CalculateDetailed(c.EntryUtc, c.ExitUtc, TermsOf(c));

        fee.Total.Should().Be(0);
    }

    /// <summary>The default terms have no windows and the absolute cap.</summary>
    [Fact]
    public void PricingTerms_Default_HasNoWindowsAndAbsoluteCap()
    {
        PricingTerms.Default.PeakWindows.Should().BeEmpty();
        PricingTerms.Default.MaxDynamicMultiplier.Should().Be(SegmentedFeeCalculator.AbsoluteMaxMultiplier);
    }
}
