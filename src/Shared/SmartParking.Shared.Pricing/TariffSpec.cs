namespace SmartParking.Shared.Pricing;

/// <summary>
/// Base tariff of SRS 3.5.1 (money in whole VND; times are Vietnam wall-clock).
/// </summary>
/// <param name="GraceEnabled">Whether a stay up to <paramref name="GraceMinutes"/> is free (Session: true; Booking: false).</param>
/// <param name="GraceMinutes">Free minutes after entry; 0 or less = no grace.</param>
/// <param name="RoundingMinutes">The stay is rounded up to a multiple of this; 0 or less = 15.</param>
/// <param name="FirstBlockMinutes">Length of the first block; 0 or less = 90.</param>
/// <param name="FirstBlockPrice">Price of the first block; negative = 30.000, 0 = free.</param>
/// <param name="HourlyPrice">Price of each hour after the first block, up to 24h; negative = 10.000.</param>
/// <param name="ExtendedBlockMinutes">Block length beyond 24h; 0 or less = 720.</param>
/// <param name="ExtendedBlockPrice">Price of each extended block; negative = 75.000.</param>
/// <param name="OvernightFee">Flat fee per overnight period, never multiplied; negative = 50.000.</param>
/// <param name="OvernightStart">Local start of the overnight period.</param>
/// <param name="OvernightEnd">Local end of the overnight period.</param>
public sealed record TariffSpec(
    bool GraceEnabled,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    TimeOnly OvernightStart,
    TimeOnly OvernightEnd)
{
    /// <summary>15' grace (on), 15' rounding, 90' = 30.000, 10.000/h, 720' = 75.000, overnight 22:00–06:00 = 50.000.</summary>
    public static readonly TariffSpec Default = new(
        GraceEnabled: true,
        GraceMinutes: 15,
        RoundingMinutes: 15,
        FirstBlockMinutes: 90,
        FirstBlockPrice: 30_000,
        HourlyPrice: 10_000,
        ExtendedBlockMinutes: 720,
        ExtendedBlockPrice: 75_000,
        OvernightFee: 50_000,
        OvernightStart: new TimeOnly(22, 0),
        OvernightEnd: new TimeOnly(6, 0));
}
