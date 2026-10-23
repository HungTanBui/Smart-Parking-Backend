using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Domain.Entities;

/// <summary>
/// One version of a lot's tariff. Changing prices creates a new version (never updated or deleted), so a
/// session or booking keeps the price that was effective when it started (BR-PAY-05).
/// The version in force at time T is the one with the latest <see cref="EffectiveFrom"/> ≤ T.
/// </summary>
public class LotPricingPolicy
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public int Version { get; private set; }

    /// <summary>UTC. May be in the future (scheduled price change).</summary>
    public DateTime EffectiveFrom { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>Admin who created the version; null for the default tariff created by the system.</summary>
    public Guid? CreatedBy { get; private set; }

    public int GraceMinutes { get; private set; }
    public int RoundingMinutes { get; private set; }
    public int FirstBlockMinutes { get; private set; }
    public long FirstBlockPrice { get; private set; }
    public long HourlyPrice { get; private set; }
    public long HourlyMotorbikePrice { get; private set; } = 5_000;
    public int ExtendedBlockMinutes { get; private set; }
    public long ExtendedBlockPrice { get; private set; }
    public long OvernightFee { get; private set; }
    public long OvernightMotorbikeFee { get; private set; } = 25_000;
    public TimeOnly OvernightStart { get; private set; }
    public TimeOnly OvernightEnd { get; private set; }
    public long MonthlyFee { get; private set; }
    public decimal MaxDynamicMultiplier { get; private set; }

    public ParkingLot ParkingLot { get; private set; } = null!;

    private LotPricingPolicy() { }

    public static LotPricingPolicy Create(Guid parkingLotId, int version, DateTime effectiveFromUtc, Guid? createdBy, PricingTerms terms)
    {
        return new LotPricingPolicy
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            Version = version,
            EffectiveFrom = DateTime.SpecifyKind(effectiveFromUtc, DateTimeKind.Utc),
            CreatedAt = DateTime.UtcNow,
            CreatedBy = createdBy,
            GraceMinutes = terms.GraceMinutes,
            RoundingMinutes = terms.RoundingMinutes,
            FirstBlockMinutes = terms.FirstBlockMinutes,
            FirstBlockPrice = terms.FirstBlockPrice,
            HourlyPrice = terms.HourlyPrice,
            HourlyMotorbikePrice = terms.HourlyMotorbikePrice,
            ExtendedBlockMinutes = terms.ExtendedBlockMinutes,
            ExtendedBlockPrice = terms.ExtendedBlockPrice,
            OvernightFee = terms.OvernightFee,
            OvernightMotorbikeFee = terms.OvernightMotorbikeFee,
            OvernightStart = terms.OvernightStart,
            OvernightEnd = terms.OvernightEnd,
            MonthlyFee = terms.MonthlyFee,
            MaxDynamicMultiplier = terms.MaxDynamicMultiplier
        };
    }

    /// <summary>Default tariff (version 1) of a new lot, effective from the lot's creation.</summary>
    public static LotPricingPolicy CreateDefault(Guid parkingLotId, DateTime effectiveFromUtc, Guid? createdBy) =>
        Create(parkingLotId, 1, effectiveFromUtc, createdBy, PricingTerms.Default);

    public PricingTerms Terms => new(
        GraceMinutes, RoundingMinutes, FirstBlockMinutes, FirstBlockPrice, HourlyPrice,
        ExtendedBlockMinutes, ExtendedBlockPrice, OvernightFee, OvernightStart, OvernightEnd,
        MonthlyFee, MaxDynamicMultiplier, HourlyMotorbikePrice, OvernightMotorbikeFee);
}
