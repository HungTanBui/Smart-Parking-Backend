using System.Text.Json.Serialization;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Dashboard of one lot for its manager. Dates and hours are Vietnam time (UTC+7). Check-ins / check-outs come
/// from the slot status history (a slot becomes Occupied = check-in, leaves Occupied = check-out).
/// <see cref="Revenue"/> is aggregated from Payment Service via gRPC (or null when Payment Service is unavailable, explained by <see cref="RevenueNote"/>).
/// The lot status is not serialized: the page already has it from the lot API. LotId (stale-response guard),
/// LotName (CSV export) and Revenue (compared to null) are read by the FE and must stay.
/// </summary>
public sealed record LotDashboardDto(
    Guid LotId,
    string LotName,
    [property: JsonIgnore] string LotStatus,
    string FromDate,
    string ToDate,
    LotSlotStatsDto Occupancy,
    int CheckIns,
    int CheckOuts,
    int? PeakHour,
    int PeakHourCheckIns,
    double? AverageParkingMinutes,
    IReadOnlyList<HourlyTrafficDto> Hourly,
    IReadOnlyList<DailyTrafficDto> Daily,
    IReadOnlyList<FloorOccupancyDto> Floors,
    IReadOnlyList<SlotTypeUsageDto> SlotTypes,
    DashboardPricingDto? Pricing,
    DashboardRevenueDto? Revenue,
    string RevenueNote,
    IReadOnlyList<int>? AvailableReportYears = null,
    DashboardHeatmapDto? Heatmap = null);

/// <summary>Check-ins / check-outs during one hour of the day (0–23, Vietnam time), summed over the range.</summary>
public sealed record HourlyTrafficDto(int Hour, int CheckIns, int CheckOuts);

/// <summary>Check-ins / check-outs of one day ("yyyy-MM-dd", Vietnam time).</summary>
public sealed record DailyTrafficDto(string Date, int CheckIns, int CheckOuts);

/// <summary>Current occupancy of one floor (free slots of a floor under maintenance count as Maintenance).</summary>
public sealed record FloorOccupancyDto(
    Guid FloorId,
    int FloorNumber,
    string Name,
    string Status,
    int Total,
    int Available,
    int Reserved,
    int Occupied,
    int Maintenance,
    int Unavailable,
    double OccupancyRate);

/// <summary>Slots of one type and how many are in use (occupied or reserved) now.</summary>
public sealed record SlotTypeUsageDto(string SlotType, int Total, int InUse);

/// <summary>Main figures of the tariff in force (whole VND).</summary>
public sealed record DashboardPricingDto(
    int Version,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    long OvernightFee,
    long MonthlyFee,
    decimal MaxDynamicMultiplier);

/// <summary>
/// Operational heatmap data combining 7x24 temporal check-in density and spatial zone/slot activity.
/// </summary>
/// <param name="WeekdayHourly">7 rows (Monday=0 through Sunday=6) each containing 24 hourly check-in counts in Vietnam time.</param>
/// <param name="Zones">Per-zone live occupancy and period check-in activity summary.</param>
/// <param name="Slots">Per-slot live reconciled status and period check-in activity count.</param>
public sealed record DashboardHeatmapDto(
    IReadOnlyList<WeekdayHeatmapRowDto> WeekdayHourly,
    IReadOnlyList<ZoneHeatmapDto> Zones,
    IReadOnlyList<SlotHeatmapDto> Slots);

/// <summary>
/// Hourly check-in distribution for one day of the week in Vietnam time.
/// </summary>
/// <param name="DayOfWeek">ISO weekday index where 0 is Monday and 6 is Sunday.</param>
/// <param name="HourlyCheckIns">24 integer check-in counts indexed by hour 0..23.</param>
public sealed record WeekdayHeatmapRowDto(int DayOfWeek, IReadOnlyList<int> HourlyCheckIns);

/// <summary>
/// Spatial occupancy and historical check-in activity metrics for a parking zone.
/// </summary>
/// <param name="ZoneId">Zone identifier.</param>
/// <param name="FloorId">Parent floor identifier.</param>
/// <param name="ZoneCode">Short zone code.</param>
/// <param name="ZoneName">Human-readable zone name.</param>
/// <param name="Total">Total active slots in the zone.</param>
/// <param name="Available">Currently available slots.</param>
/// <param name="Reserved">Currently reserved slots.</param>
/// <param name="Occupied">Currently occupied slots.</param>
/// <param name="Maintenance">Currently under maintenance slots.</param>
/// <param name="Unavailable">Currently unavailable slots.</param>
/// <param name="OccupancyRate">Current percentage of slots in use (occupied + reserved).</param>
/// <param name="CheckIns">Total check-in transitions recorded in this zone during the queried range.</param>
public sealed record ZoneHeatmapDto(
    Guid ZoneId,
    Guid FloorId,
    string ZoneCode,
    string ZoneName,
    int Total,
    int Available,
    int Reserved,
    int Occupied,
    int Maintenance,
    int Unavailable,
    double OccupancyRate,
    int CheckIns);

/// <summary>
/// Live status and period check-in frequency for a single parking slot in the spatial heatmap.
/// </summary>
/// <param name="SlotId">Slot identifier.</param>
/// <param name="FloorId">Parent floor identifier.</param>
/// <param name="ZoneId">Parent zone identifier.</param>
/// <param name="SlotCode">Human-readable slot code.</param>
/// <param name="Status">Live reconciled status string.</param>
/// <param name="SlotType">Normalized slot type (Standard or EV).</param>
/// <param name="IsNearElevator">Whether the slot is located near an elevator.</param>
/// <param name="Row">Optional 2D layout grid row.</param>
/// <param name="Col">Optional 2D layout grid column.</param>
/// <param name="CheckIns">Check-in count recorded on this slot during the queried range.</param>
public sealed record SlotHeatmapDto(
    Guid SlotId,
    Guid FloorId,
    Guid ZoneId,
    string SlotCode,
    string Status,
    string SlotType,
    bool IsNearElevator,
    int? Row,
    int? Col,
    int CheckIns);
