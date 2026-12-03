using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Domain.ValueObjects;

/// <summary>
/// Snapshot of pricing terms used for calculating reservation fees.
/// </summary>
/// <param name="GraceMinutes">Free minutes after entry before any fee.</param>
/// <param name="RoundingMinutes">Billing rounds the stay up to this many minutes.</param>
/// <param name="FirstBlockMinutes">Length of the first billing block, in minutes.</param>
/// <param name="FirstBlockPrice">Price of the first block, whole VND.</param>
/// <param name="HourlyPrice">Price of each hour after the first block, whole VND.</param>
/// <param name="ExtendedBlockMinutes">Block length for stays beyond 24 hours, in minutes.</param>
/// <param name="ExtendedBlockPrice">Price of each extended block, whole VND.</param>
/// <param name="OvernightFee">Flat overnight fee, whole VND.</param>
/// <param name="OvernightStart">Local start of the overnight period.</param>
/// <param name="OvernightEnd">Local end of the overnight period.</param>
/// <param name="MonthlyFee">Monthly pass price, whole VND.</param>
public sealed record PricingTerms(
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    TimeOnly OvernightStart,
    TimeOnly OvernightEnd,
    long MonthlyFee)
{
    /// <summary>
    /// Default tariff: 15 min grace, 15 min rounding, first 90 min 30.000đ, then 10.000đ/hour,
    /// beyond 24h 75.000đ per 12h block, overnight 22:00–06:00 50.000đ, monthly 1.600.000đ.
    /// </summary>
    public static readonly PricingTerms Default = new(
        GraceMinutes: 15,
        RoundingMinutes: 15,
        FirstBlockMinutes: 90,
        FirstBlockPrice: 30_000,
        HourlyPrice: 10_000,
        ExtendedBlockMinutes: 720,
        ExtendedBlockPrice: 75_000,
        OvernightFee: 50_000,
        OvernightStart: new TimeOnly(22, 0),
        OvernightEnd: new TimeOnly(6, 0),
        MonthlyFee: 1_600_000);

    /// <summary>
    /// Weekly peak schedule of the lot's tariff, multipliers already capped by Parking; empty = no peak hours (also
    /// when Parking cannot be reached).
    /// </summary>
    public IReadOnlyList<PeakWindowSpec> PeakWindows { get; init; } = [];

    /// <summary>Lot cap of any multiplier; the calculator never goes above <see cref="SegmentedFeeCalculator.AbsoluteMaxMultiplier"/>.</summary>
    public decimal MaxDynamicMultiplier { get; init; } = SegmentedFeeCalculator.AbsoluteMaxMultiplier;
}
