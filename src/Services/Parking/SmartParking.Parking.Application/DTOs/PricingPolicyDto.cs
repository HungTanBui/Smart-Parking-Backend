using System.Text.Json.Serialization;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// One tariff version. Money in whole VND; effectiveFrom/createdAt UTC ("Z"); overnight and peak times local "HH:mm".
/// <see cref="IsCurrent"/>: the version in force now; <see cref="IsScheduled"/>: effective in the future.
/// <see cref="CreatedBy"/> is only filled for admins. Lot id (in the path), the constant currency and the audit id
/// are not serialized: no client reads them. <see cref="CreatedAt"/> is null (omitted) in the update response.
/// </summary>
public sealed record PricingPolicyDto(
    Guid Id,
    [property: JsonIgnore] Guid ParkingLotId,
    int Version,
    DateTime EffectiveFrom,
    bool IsCurrent,
    bool IsScheduled,
    [property: JsonIgnore] string Currency,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    string OvernightStart,
    string OvernightEnd,
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    string PeakStart,
    string PeakEnd,
    int OccupancyThresholdPercent,
    string? SecondPeakStart,
    string? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? CreatedAt,
    [property: JsonIgnore] Guid? CreatedBy)
{
    public static PricingPolicyDto From(LotPricingPolicy p, DateTime nowUtc, Guid? currentPolicyId, bool includeAudit) => new(
        p.Id,
        p.ParkingLotId,
        p.Version,
        Utc(p.EffectiveFrom),
        IsCurrent: p.Id == currentPolicyId,
        IsScheduled: Utc(p.EffectiveFrom) > nowUtc,
        Currency: "VND",
        p.GraceMinutes,
        p.RoundingMinutes,
        p.FirstBlockMinutes,
        p.FirstBlockPrice,
        p.HourlyPrice,
        p.ExtendedBlockMinutes,
        p.ExtendedBlockPrice,
        p.OvernightFee,
        p.OvernightStart.ToString("HH:mm"),
        p.OvernightEnd.ToString("HH:mm"),
        p.MonthlyFee,
        p.MaxDynamicMultiplier,
        p.PeakStart.ToString("HH:mm"),
        p.PeakEnd.ToString("HH:mm"),
        p.OccupancyThresholdPercent,
        p.SecondPeakStart?.ToString("HH:mm"),
        p.SecondPeakEnd?.ToString("HH:mm"),
        p.PeakWeekdaysOnly,
        p.PeakMultiplier,
        p.OccupancyMultiplier,
        Utc(p.CreatedAt),
        includeAudit ? p.CreatedBy : null);

    private static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

/// <summary>
/// Public "tariff in force" (GET pricing): only the version and the prices. Version id, current/scheduled flags and
/// audit data belong to the history view.
/// </summary>
public sealed record EffectivePricingDto(
    int Version,
    DateTime EffectiveFrom,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    string OvernightStart,
    string OvernightEnd,
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    string PeakStart,
    string PeakEnd,
    int OccupancyThresholdPercent,
    string? SecondPeakStart,
    string? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier)
{
    public static EffectivePricingDto From(PricingPolicyDto p) => new(
        p.Version,
        p.EffectiveFrom,
        p.GraceMinutes,
        p.RoundingMinutes,
        p.FirstBlockMinutes,
        p.FirstBlockPrice,
        p.HourlyPrice,
        p.ExtendedBlockMinutes,
        p.ExtendedBlockPrice,
        p.OvernightFee,
        p.OvernightStart,
        p.OvernightEnd,
        p.MonthlyFee,
        p.MaxDynamicMultiplier,
        p.PeakStart,
        p.PeakEnd,
        p.OccupancyThresholdPercent,
        p.SecondPeakStart,
        p.SecondPeakEnd,
        p.PeakWeekdaysOnly,
        p.PeakMultiplier,
        p.OccupancyMultiplier);
}
