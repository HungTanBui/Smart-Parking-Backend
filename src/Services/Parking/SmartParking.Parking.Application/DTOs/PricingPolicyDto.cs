using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// One tariff version. Money in whole VND; effectiveFrom/createdAt UTC ("Z"); overnight times local "HH:mm".
/// <see cref="IsCurrent"/>: the version in force now; <see cref="IsScheduled"/>: effective in the future.
/// <see cref="CreatedBy"/> is only filled for admins.
/// </summary>
public sealed record PricingPolicyDto(
    Guid Id,
    Guid ParkingLotId,
    int Version,
    DateTime EffectiveFrom,
    bool IsCurrent,
    bool IsScheduled,
    string Currency,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    long HourlyMotorbikePrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    long OvernightMotorbikeFee,
    string OvernightStart,
    string OvernightEnd,
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    DateTime CreatedAt,
    Guid? CreatedBy)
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
        p.HourlyMotorbikePrice,
        p.ExtendedBlockMinutes,
        p.ExtendedBlockPrice,
        p.OvernightFee,
        p.OvernightMotorbikeFee,
        p.OvernightStart.ToString("HH:mm"),
        p.OvernightEnd.ToString("HH:mm"),
        p.MonthlyFee,
        p.MaxDynamicMultiplier,
        Utc(p.CreatedAt),
        includeAudit ? p.CreatedBy : null);

    private static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
