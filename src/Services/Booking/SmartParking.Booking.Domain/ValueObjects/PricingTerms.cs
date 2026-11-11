namespace SmartParking.Booking.Domain.ValueObjects;

/// <summary>
/// Snapshot of pricing terms used for calculating reservation fees.
/// </summary>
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
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    TimeOnly PeakStart,
    TimeOnly PeakEnd,
    int OccupancyThresholdPercent,
    TimeOnly? SecondPeakStart,
    TimeOnly? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier)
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
        MonthlyFee: 1_600_000,
        MaxDynamicMultiplier: 1.5m,
        PeakStart: new TimeOnly(7, 0),
        PeakEnd: new TimeOnly(9, 0),
        OccupancyThresholdPercent: 85,
        SecondPeakStart: new TimeOnly(17, 0),
        SecondPeakEnd: new TimeOnly(19, 0),
        PeakWeekdaysOnly: true,
        PeakMultiplier: 1.2m,
        OccupancyMultiplier: 1.3m);
}
