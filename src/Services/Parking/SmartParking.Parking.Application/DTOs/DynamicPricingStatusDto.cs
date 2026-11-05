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
    decimal MaxDynamicMultiplier);
