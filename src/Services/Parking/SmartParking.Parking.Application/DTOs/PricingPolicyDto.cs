using System.Text.Json.Serialization;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// One tariff version. Money in whole VND; effectiveFrom/createdAt UTC ("Z"); overnight and peak times local "HH:mm".
/// <see cref="IsCurrent"/>: the version in force now; <see cref="IsScheduled"/>: effective in the future.
/// <see cref="CreatedBy"/> is only filled for admins. Lot id (in the path), the constant currency and the audit id
/// are not serialized: no client reads them. <see cref="CreatedAt"/> is null (omitted) in the update response.
/// </summary>
/// <param name="Id">Tariff version id.</param>
/// <param name="ParkingLotId">Lot the version belongs to (not serialized).</param>
/// <param name="Version">Version number of the tariff.</param>
/// <param name="EffectiveFrom">UTC time the version takes effect.</param>
/// <param name="IsCurrent">Whether this is the version in force now.</param>
/// <param name="IsScheduled">Whether the version takes effect in the future.</param>
/// <param name="Currency">Currency code, always VND (not serialized).</param>
/// <param name="GraceMinutes">Free minutes after entry before any fee.</param>
/// <param name="RoundingMinutes">Billing rounds the stay up to this many minutes.</param>
/// <param name="FirstBlockMinutes">Length of the first billing block, in minutes.</param>
/// <param name="FirstBlockPrice">Price of the first block, whole VND.</param>
/// <param name="HourlyPrice">Price of each hour after the first block, whole VND.</param>
/// <param name="ExtendedBlockMinutes">Block length for stays beyond 24 hours, in minutes.</param>
/// <param name="ExtendedBlockPrice">Price of each extended block, whole VND.</param>
/// <param name="OvernightFee">Flat overnight fee, whole VND.</param>
/// <param name="OvernightStart">Local start of the overnight period, "HH:mm".</param>
/// <param name="OvernightEnd">Local end of the overnight period, "HH:mm".</param>
/// <param name="MonthlyFee">Monthly pass price, whole VND.</param>
/// <param name="MaxDynamicMultiplier">Upper bound of any dynamic multiplier.</param>
/// <param name="PeakStart">Local start of the first legacy peak window.</param>
/// <param name="PeakEnd">Local end of the first legacy peak window.</param>
/// <param name="OccupancyThresholdPercent">Occupancy percentage above which the lot counts as nearly full.</param>
/// <param name="SecondPeakStart">Local start of the second legacy peak window; null when there is none.</param>
/// <param name="SecondPeakEnd">Local end of the second legacy peak window; null when there is none.</param>
/// <param name="PeakWeekdaysOnly">Whether the legacy peak windows apply Monday to Friday only.</param>
/// <param name="PeakMultiplier">Shared peak multiplier, used by windows without their own one.</param>
/// <param name="OccupancyMultiplier">Multiplier applied while the lot is nearly full.</param>
/// <param name="CreatedAt">UTC creation time; null in the update response.</param>
/// <param name="CreatedBy">Admin who created the version; only filled for admins (not serialized).</param>
public sealed record PricingPolicyDto(
    Guid Id,
    [property: JsonIgnore] Guid ParkingLotId,
    int Version,
    DateTime EffectiveFrom,
    bool IsCurrent,
    bool IsScheduled,
    [property: JsonIgnore] string Currency,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    string OvernightStart,
    string OvernightEnd,
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    string PeakStart,
    string PeakEnd,
    int OccupancyThresholdPercent,
    string? SecondPeakStart,
    string? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? CreatedAt,
    [property: JsonIgnore] Guid? CreatedBy)
{
    /// <summary>
    /// Maps a stored tariff version, its weekly peak schedule included.
    /// </summary>
    /// <param name="p">Stored version.</param>
    /// <param name="nowUtc">Current UTC time, to flag scheduled versions.</param>
    /// <param name="currentPolicyId">Id of the version in force, to flag the current one.</param>
    /// <param name="includeAudit">Whether to fill the creator (admins only).</param>
    /// <returns>The version for the API.</returns>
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
        p.ExtendedBlockMinutes,
        p.ExtendedBlockPrice,
        p.OvernightFee,
        p.OvernightStart.ToString("HH:mm"),
        p.OvernightEnd.ToString("HH:mm"),
        p.MonthlyFee,
        p.MaxDynamicMultiplier,
        p.PeakStart.ToString("HH:mm"),
        p.PeakEnd.ToString("HH:mm"),
        p.OccupancyThresholdPercent,
        p.SecondPeakStart?.ToString("HH:mm"),
        p.SecondPeakEnd?.ToString("HH:mm"),
        p.PeakWeekdaysOnly,
        p.PeakMultiplier,
        p.OccupancyMultiplier,
        Utc(p.CreatedAt),
        includeAudit ? p.CreatedBy : null)
    {
        PeakWindows = PeakWindowDto.FromSchedule(p.Terms.EffectivePeakWindows)
    };

    /// <summary>Weekly peak-hour schedule; versions saved before it existed show their two legacy windows.</summary>
    public IReadOnlyList<PeakWindowDto> PeakWindows { get; init; } = [];

    private static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

/// <summary>
/// Public "tariff in force" (GET pricing): only the version and the prices. Version id, current/scheduled flags and
/// audit data belong to the history view.
/// </summary>
/// <param name="Version">Version number of the tariff.</param>
/// <param name="EffectiveFrom">UTC time the version takes effect.</param>
/// <param name="GraceMinutes">Free minutes after entry before any fee.</param>
/// <param name="RoundingMinutes">Billing rounds the stay up to this many minutes.</param>
/// <param name="FirstBlockMinutes">Length of the first billing block, in minutes.</param>
/// <param name="FirstBlockPrice">Price of the first block, whole VND.</param>
/// <param name="HourlyPrice">Price of each hour after the first block, whole VND.</param>
/// <param name="ExtendedBlockMinutes">Block length for stays beyond 24 hours, in minutes.</param>
/// <param name="ExtendedBlockPrice">Price of each extended block, whole VND.</param>
/// <param name="OvernightFee">Flat overnight fee, whole VND.</param>
/// <param name="OvernightStart">Local start of the overnight period.</param>
/// <param name="OvernightEnd">Local end of the overnight period.</param>
/// <param name="MonthlyFee">Monthly pass price, whole VND.</param>
/// <param name="MaxDynamicMultiplier">Upper bound of any dynamic multiplier.</param>
/// <param name="PeakStart">Local start of the first legacy peak window.</param>
/// <param name="PeakEnd">Local end of the first legacy peak window.</param>
/// <param name="OccupancyThresholdPercent">Occupancy percentage above which the lot counts as nearly full.</param>
/// <param name="SecondPeakStart">Local start of the second legacy peak window; null when there is none.</param>
/// <param name="SecondPeakEnd">Local end of the second legacy peak window; null when there is none.</param>
/// <param name="PeakWeekdaysOnly">Whether the legacy peak windows apply Monday to Friday only.</param>
/// <param name="PeakMultiplier">Shared peak multiplier, used by windows without their own one.</param>
/// <param name="OccupancyMultiplier">Multiplier applied while the lot is nearly full.</param>
public sealed record EffectivePricingDto(
    int Version,
    DateTime EffectiveFrom,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    string OvernightStart,
    string OvernightEnd,
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    string PeakStart,
    string PeakEnd,
    int OccupancyThresholdPercent,
    string? SecondPeakStart,
    string? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier)
{
    /// <summary>
    /// Keeps only the public fields of a version.
    /// </summary>
    /// <param name="p">Full version.</param>
    /// <returns>The tariff in force for customers.</returns>
    public static EffectivePricingDto From(PricingPolicyDto p) => new(
        p.Version,
        p.EffectiveFrom,
        p.GraceMinutes,
        p.RoundingMinutes,
        p.FirstBlockMinutes,
        p.FirstBlockPrice,
        p.HourlyPrice,
        p.ExtendedBlockMinutes,
        p.ExtendedBlockPrice,
        p.OvernightFee,
        p.OvernightStart,
        p.OvernightEnd,
        p.MonthlyFee,
        p.MaxDynamicMultiplier,
        p.PeakStart,
        p.PeakEnd,
        p.OccupancyThresholdPercent,
        p.SecondPeakStart,
        p.SecondPeakEnd,
        p.PeakWeekdaysOnly,
        p.PeakMultiplier,
        p.OccupancyMultiplier)
    {
        PeakWindows = p.PeakWindows
    };

    /// <summary>Weekly peak-hour schedule of the tariff in force.</summary>
    public IReadOnlyList<PeakWindowDto> PeakWindows { get; init; } = [];
}

/// <summary>One peak window: Vietnam times "HH:mm", ISO days (1 = Monday … 7 = Sunday), optional own multiplier.</summary>
/// <param name="Start">Local start, "HH:mm".</param>
/// <param name="End">Local end, "HH:mm"; before the start = crosses midnight.</param>
/// <param name="Days">ISO days the window starts on (1 = Monday … 7 = Sunday).</param>
/// <param name="Multiplier">Own multiplier; null = shared peak multiplier.</param>
public sealed record PeakWindowDto(string Start, string End, IReadOnlyList<int> Days, decimal? Multiplier)
{
    /// <summary>
    /// Maps a schedule for the API.
    /// </summary>
    /// <param name="windows">Domain windows.</param>
    /// <returns>The windows in the same order.</returns>
    public static IReadOnlyList<PeakWindowDto> FromSchedule(IEnumerable<PeakWindow> windows) =>
        windows.Select(w => new PeakWindowDto(w.Start.ToString("HH:mm"), w.End.ToString("HH:mm"), PeakWindow.ToIsoDays(w.Days), w.Multiplier)).ToList();
}
