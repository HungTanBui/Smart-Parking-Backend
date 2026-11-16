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
    public int ExtendedBlockMinutes { get; private set; }
    public long ExtendedBlockPrice { get; private set; }
    public long OvernightFee { get; private set; }
    public TimeOnly OvernightStart { get; private set; }
    public TimeOnly OvernightEnd { get; private set; }
    public long MonthlyFee { get; private set; }
    /// <summary>Cap of every dynamic multiplier (BR-PAY-05: at most 150% of the base rate).</summary>
    public decimal MaxDynamicMultiplier { get; private set; }

    /// <summary>Local (Vietnam) start of the first peak window for dynamic pricing.</summary>
    public TimeOnly PeakStart { get; private set; }

    /// <summary>Local (Vietnam) end of the peak window (exclusive); before <see cref="PeakStart"/> = crosses midnight.</summary>
    public TimeOnly PeakEnd { get; private set; }

    /// <summary>Dynamic pricing applies when strictly more than this percentage of usable slots is in use.</summary>
    public int OccupancyThresholdPercent { get; private set; }

    /// <summary>Optional second peak window (both null = none).</summary>
    public TimeOnly? SecondPeakStart { get; private set; }

    public TimeOnly? SecondPeakEnd { get; private set; }

    /// <summary>Peak windows only apply Monday to Friday (Vietnam calendar day).</summary>
    public bool PeakWeekdaysOnly { get; private set; }

    /// <summary>Multiplier for entering during a peak window.</summary>
    public decimal PeakMultiplier { get; private set; }

    /// <summary>Multiplier for entering while the lot is nearly full.</summary>
    public decimal OccupancyMultiplier { get; private set; }

    /// <summary>
    /// Weekly peak-hour schedule; null for versions saved before it existed (their two legacy windows apply).
    /// </summary>
    public IReadOnlyList<PeakWindow>? PeakWindows { get; private set; }

    public ParkingLot ParkingLot { get; private set; } = null!;

    private LotPricingPolicy() { }

    /// <summary>
    /// Creates a tariff version. The legacy peak columns get a summary of the weekly schedule.
    /// </summary>
    /// <param name="parkingLotId">Lot of the tariff.</param>
    /// <param name="version">Version number (latest + 1).</param>
    /// <param name="effectiveFromUtc">When the version starts to apply (UTC).</param>
    /// <param name="createdBy">Manager who saved it; null for the system default.</param>
    /// <param name="terms">Prices, times, multipliers and weekly peak schedule.</param>
    /// <returns>The new version, not yet saved.</returns>
    public static LotPricingPolicy Create(Guid parkingLotId, int version, DateTime effectiveFromUtc, Guid? createdBy, PricingTerms terms)
    {
        // Legacy columns keep a summary of the schedule for readers that only know them
        terms = terms.WithLegacySummary();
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
            ExtendedBlockMinutes = terms.ExtendedBlockMinutes,
            ExtendedBlockPrice = terms.ExtendedBlockPrice,
            OvernightFee = terms.OvernightFee,
            OvernightStart = terms.OvernightStart,
            OvernightEnd = terms.OvernightEnd,
            MonthlyFee = terms.MonthlyFee,
            MaxDynamicMultiplier = terms.MaxDynamicMultiplier,
            PeakStart = terms.PeakStart,
            PeakEnd = terms.PeakEnd,
            OccupancyThresholdPercent = terms.OccupancyThresholdPercent,
            SecondPeakStart = terms.SecondPeakStart,
            SecondPeakEnd = terms.SecondPeakEnd,
            PeakWeekdaysOnly = terms.PeakWeekdaysOnly,
            PeakMultiplier = terms.PeakMultiplier,
            OccupancyMultiplier = terms.OccupancyMultiplier,
            PeakWindows = terms.PeakWindows?.ToList()
        };
    }

    /// <summary>Default tariff (version 1) of a new lot, effective from the lot's creation.</summary>
    /// <param name="parkingLotId">The new lot.</param>
    /// <param name="effectiveFromUtc">The lot's creation time (UTC).</param>
    /// <param name="createdBy">Creator, or null for the system.</param>
    /// <returns>Version 1 with the default tariff.</returns>
    public static LotPricingPolicy CreateDefault(Guid parkingLotId, DateTime effectiveFromUtc, Guid? createdBy) =>
        Create(parkingLotId, 1, effectiveFromUtc, createdBy, PricingTerms.Default);

    public PricingTerms Terms => new(
        GraceMinutes, RoundingMinutes, FirstBlockMinutes, FirstBlockPrice, HourlyPrice,
        ExtendedBlockMinutes, ExtendedBlockPrice, OvernightFee, OvernightStart, OvernightEnd,
        MonthlyFee, MaxDynamicMultiplier, PeakStart, PeakEnd, OccupancyThresholdPercent,
        SecondPeakStart, SecondPeakEnd, PeakWeekdaysOnly, PeakMultiplier, OccupancyMultiplier)
    {
        PeakWindows = PeakWindows
    };
}
