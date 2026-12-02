using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Test helper for tariffs written with the legacy peak fields. Since the schedule is the only peak source, a test
/// that changes those fields must also store the schedule they stand for, exactly as migration FillLegacyPeakWindows
/// did for real tariffs; otherwise the test would silently price with the default schedule.
/// </summary>
public static class LegacyTariffExtensions
{
    /// <summary>Copy whose schedule is the one its legacy peak fields describe.</summary>
    /// <param name="terms">Tariff carrying the legacy peak fields under test.</param>
    /// <returns>The tariff with <see cref="PricingTerms.PeakWindows"/> = <see cref="PricingTerms.LegacyWindows"/>.</returns>
    public static PricingTerms LegacyScheduled(this PricingTerms terms) => terms with { PeakWindows = terms.LegacyWindows() };
}
