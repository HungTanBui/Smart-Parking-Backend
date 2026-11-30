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
    IReadOnlyList<int>? AvailableReportYears = null);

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
