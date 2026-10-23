namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>
/// Tariff parameters of SRS 3.5.1 (money in whole VND). Overnight times are local (Vietnam) wall-clock times.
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
    long HourlyMotorbikePrice = 5_000,
    long OvernightMotorbikeFee = 25_000)
{
    /// <summary>
    /// Default tariff of SRS 3.5.1: 15 min grace, 15 min rounding, first 90 min 30.000đ, then 10.000đ/hour (motorbike 5.000đ/hour),
    /// beyond 24h 75.000đ per 12h block, overnight 22:00–06:00 50.000đ (motorbike 25.000đ), monthly 1.600.000đ, dynamic pricing ≤ ×1.5.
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
        HourlyMotorbikePrice: 5_000,
        OvernightMotorbikeFee: 25_000);
}
