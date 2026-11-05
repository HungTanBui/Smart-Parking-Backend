namespace SmartParking.Parking.API.DTOs;

/// <summary>
/// PUT /api/v1/parking-lots/{lotId}/pricing: creates a new tariff version.
/// Money in whole VND; overnight and peak times local "HH:mm"; effectiveFrom ISO-8601 (UTC "Z" or with offset), empty = now.
/// occupancyThresholdPercent: whole percent (70–95); peakMultiplier / occupancyMultiplier 1.0–1.5; secondPeakStart /
/// secondPeakEnd "HH:mm", both "" = no second window. Any of them not sent = keep the current value.
/// </summary>
public class UpdatePricingRequest
{
    public DateTime? EffectiveFrom { get; init; }
    public int? GraceMinutes { get; init; }
    public int? RoundingMinutes { get; init; }
    public int? FirstBlockMinutes { get; init; }
    public long? FirstBlockPrice { get; init; }
    public long? HourlyPrice { get; init; }
    public int? ExtendedBlockMinutes { get; init; }
    public long? ExtendedBlockPrice { get; init; }
    public long? OvernightFee { get; init; }
    public string? OvernightStart { get; init; }
    public string? OvernightEnd { get; init; }
    public long? MonthlyFee { get; init; }
    public decimal? MaxDynamicMultiplier { get; init; }
    public string? PeakStart { get; init; }
    public string? PeakEnd { get; init; }
    public int? OccupancyThresholdPercent { get; init; }
    public string? SecondPeakStart { get; init; }
    public string? SecondPeakEnd { get; init; }
    public bool? PeakWeekdaysOnly { get; init; }
    public decimal? PeakMultiplier { get; init; }
    public decimal? OccupancyMultiplier { get; init; }
}
