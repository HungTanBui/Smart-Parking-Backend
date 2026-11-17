namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Dynamic pricing in force right now for a lot (US-6.2), shown to customers before they drive in.
/// <see cref="Reason"/>: None, PeakHour, HighOccupancy or PeakHourAndHighOccupancy. Peak times are local "HH:mm";
/// <see cref="OccupancyRate"/> is the percentage of usable slots in use, one decimal; above
/// <see cref="OccupancyThresholdPercent"/> the lot counts as nearly full (released 5 points below). The second peak
/// window is null when the lot has none; <see cref="PeakWeekdaysOnly"/>: peak hours only Monday to Friday.
/// <see cref="PeakMultiplier"/> and <see cref="OccupancyMultiplier"/> apply to each trigger; both active = the higher
/// one, never above <see cref="MaxDynamicMultiplier"/>. Customers see every case before confirming.
/// </summary>
/// <param name="Active">Whether a car entering now gets a dynamic price.</param>
/// <param name="Multiplier">Multiplier a car entering now would get.</param>
/// <param name="Reason">None, PeakHour, HighOccupancy or PeakHourAndHighOccupancy.</param>
/// <param name="PeakStart">Local start of the first legacy peak window.</param>
/// <param name="PeakEnd">Local end of the first legacy peak window.</param>
/// <param name="OccupancyRate">Percentage of usable slots in use, one decimal.</param>
/// <param name="OccupancyThresholdPercent">Occupancy percentage above which the lot counts as nearly full.</param>
/// <param name="SecondPeakStart">Local start of the second legacy peak window; null when there is none.</param>
/// <param name="SecondPeakEnd">Local end of the second legacy peak window; null when there is none.</param>
/// <param name="PeakWeekdaysOnly">Whether the legacy peak windows apply Monday to Friday only.</param>
/// <param name="PeakMultiplier">Shared peak multiplier, used by windows without their own one.</param>
/// <param name="OccupancyMultiplier">Multiplier applied while the lot is nearly full.</param>
/// <param name="MaxDynamicMultiplier">Upper bound of any dynamic multiplier.</param>
public sealed record DynamicPricingStatusDto(
    bool Active,
    decimal Multiplier,
    string Reason,
    string PeakStart,
    string PeakEnd,
    double OccupancyRate,
    int OccupancyThresholdPercent,
    string? SecondPeakStart,
    string? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier,
    decimal MaxDynamicMultiplier)
{
    /// <summary>Whole weekly peak-hour schedule.</summary>
    public IReadOnlyList<PeakWindowDto> PeakWindows { get; init; } = [];

    /// <summary>Windows that start today (Vietnam calendar), for the notice shown to customers.</summary>
    public IReadOnlyList<PeakWindowDto> TodayPeakWindows { get; init; } = [];
}
