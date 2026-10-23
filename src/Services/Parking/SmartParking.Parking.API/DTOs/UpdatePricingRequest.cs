namespace SmartParking.Parking.API.DTOs;

/// <summary>
/// PUT /api/v1/parking-lots/{lotId}/pricing: creates a new tariff version.
/// Money in whole VND; overnight times local "HH:mm"; effectiveFrom ISO-8601 (UTC "Z" or with offset), empty = now.
/// </summary>
public class UpdatePricingRequest
{
    public DateTime? EffectiveFrom { get; init; }
    public int? GraceMinutes { get; init; }
    public int? RoundingMinutes { get; init; }
    public int? FirstBlockMinutes { get; init; }
    public long? FirstBlockPrice { get; init; }
    public long? HourlyPrice { get; init; }
    public long? HourlyMotorbikePrice { get; init; }
    public int? ExtendedBlockMinutes { get; init; }
    public long? ExtendedBlockPrice { get; init; }
    public long? OvernightFee { get; init; }
    public long? OvernightMotorbikeFee { get; init; }
    public string? OvernightStart { get; init; }
    public string? OvernightEnd { get; init; }
    public long? MonthlyFee { get; init; }
    public decimal? MaxDynamicMultiplier { get; init; }
}
