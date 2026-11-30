using FluentAssertions;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Tests.Domain;

/// <summary>
/// Tests for <see cref="PricingTerms"/>.
/// </summary>
public class PricingTermsTests
{
    /// <summary>
    /// Verifies legacy-peak equality treats partial second-peak values as mismatches and drops an unpaired second window.
    /// </summary>
    [Fact]
    public void PricingTerms_HasSameLegacyPeakAs_AndEffectivePeakWindows_HandlePartialSecondPeak()
    {
        var baseTerms = PricingTerms.Default;
        baseTerms.HasSameLegacyPeakAs(baseTerms with { PeakEnd = new TimeOnly(10, 0) }).Should().BeFalse();
        baseTerms.HasSameLegacyPeakAs(baseTerms with { SecondPeakStart = new TimeOnly(16, 0) }).Should().BeFalse();
        baseTerms.HasSameLegacyPeakAs(baseTerms with { SecondPeakEnd = new TimeOnly(20, 0) }).Should().BeFalse();

        // A second window with one end missing does not exist: the legacy fields convert to the first window only
        var partialSecond = baseTerms with { SecondPeakEnd = null };
        partialSecond.LegacyWindows().Should().HaveCount(1);
    }
}
