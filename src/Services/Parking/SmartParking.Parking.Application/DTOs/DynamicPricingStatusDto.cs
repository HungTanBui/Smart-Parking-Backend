namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Dynamic pricing in force right now for a lot (US-6.2), shown to customers before they drive in.
/// <see cref="Reason"/>: None or PeakHour. Peak times are local "HH:mm"; <see cref="OccupancyRate"/> is the percentage
/// of usable slots in use, one decimal (information only, it does not change the price). The second peak window is
/// null when the lot has none; <see cref="PeakWeekdaysOnly"/>: peak hours only Monday to Friday.
/// <see cref="PeakMultiplier"/> applies in peak hours, never above <see cref="MaxDynamicMultiplier"/>.
/// </summary>
/// <param name="Active">Whether a car entering now gets a dynamic price.</param>
/// <param name="Multiplier">Multiplier a car entering now would get.</param>
/// <param name="Reason">None or PeakHour.</param>
/// <param name="PeakStart">Local start of the first legacy peak window.</param>
/// <param name="PeakEnd">Local end of the first legacy peak window.</param>
/// <param name="OccupancyRate">Percentage of usable slots in use, one decimal.</param>
/// <param name="SecondPeakStart">Local start of the second legacy peak window; null when there is none.</param>
/// <param name="SecondPeakEnd">Local end of the second legacy peak window; null when there is none.</param>
/// <param name="PeakWeekdaysOnly">Whether the legacy peak windows apply Monday to Friday only.</param>
/// <param name="PeakMultiplier">Shared peak multiplier, used by windows without their own one.</param>
/// <param name="MaxDynamicMultiplier">Upper bound of any dynamic multiplier.</param>
public sealed record DynamicPricingStatusDto(
    bool Active,
    decimal Multiplier,
    string Reason,
    string PeakStart,
    string PeakEnd,
    double OccupancyRate,
    string? SecondPeakStart,
    string? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal MaxDynamicMultiplier)
{
    /// <summary>Whole weekly peak-hour schedule.</summary>
    public IReadOnlyList<PeakWindowDto> PeakWindows { get; init; } = [];

    /// <summary>Windows that start today (Vietnam calendar), for the notice shown to customers.</summary>
    public IReadOnlyList<PeakWindowDto> TodayPeakWindows { get; init; } = [];
}
