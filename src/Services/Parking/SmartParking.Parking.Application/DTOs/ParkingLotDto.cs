using System.Text.Json.Serialization;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Parking lot returned by /api/v1/parking-lots. Enums are strings; times are UTC (with "Z");
/// opening hours are local "HH:mm". Audit ids (createdBy/updatedBy) are never serialized: no client reads them.
/// The manager id is only filled for admins (the manager routes clear it) and, like the price and the distance
/// (only set by the search), is omitted while null; no client compares these to null.
/// </summary>
public sealed record ParkingLotDto(
    Guid Id,
    string Code,
    string Name,
    string Address,
    string? Description,
    decimal Latitude,
    decimal Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude,
    string Status,
    string? StatusReason,
    bool IsActive,
    bool Is24Hours,
    string? OpenTime,
    string? CloseTime,
    string? ContactPhone,
    decimal? HeightLimitMeters,
    bool IsCovered,
    IReadOnlyList<string> Amenities,
    int SearchRadiusMeters,
    IReadOnlyList<string> SupportedVehicleTypes,
    int TotalFloors,
    int TotalCapacity,
    LotSlotStatsDto Slots,
    DateTime CreatedAt,
    [property: JsonIgnore] Guid? CreatedBy,
    DateTime? UpdatedAt,
    [property: JsonIgnore] Guid? UpdatedBy,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? HourlyPrice = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? DistanceMeters = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DistanceText = null,
    bool HasEvCharging = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ManagerId = null,
    int PenaltySlotCount = 0,
    int AvailablePenaltySlotCount = 0)
{
    /// <summary>
    /// Maps a <see cref="ParkingLot"/> entity and aggregated slot counts to a <see cref="ParkingLotDto"/>.
    /// </summary>
    /// <param name="lot">The parking lot entity.</param>
    /// <param name="counts">Aggregated slot counts, or <c>null</c> when unavailable.</param>
    /// <param name="includeAudit">Whether audit fields and <c>ManagerId</c> are populated.</param>
    /// <param name="hourlyPrice">Effective hourly price in VND, when computed.</param>
    /// <param name="distanceMeters">Distance from the user in meters, when computed.</param>
    /// <param name="distanceText">Formatted distance text, when computed.</param>
    /// <param name="hasEvCharging">Optional EV charging availability override.</param>
    /// <returns>The mapped <see cref="ParkingLotDto"/>.</returns>
    public static ParkingLotDto From(
        ParkingLot lot,
        LotSlotCounts? counts,
        bool includeAudit,
        long? hourlyPrice = null,
        double? distanceMeters = null,
        string? distanceText = null,
        bool? hasEvCharging = null)
    {
        var slotCounts = counts ?? LotSlotCounts.Empty;
        var hasSlotsInCounts = slotCounts.Total > 0 || slotCounts.PenaltySlotCount > 0;
        var totalCapacity = hasSlotsInCounts ? slotCounts.Total : lot.TotalCapacity;
        var isEv = hasEvCharging ?? lot.Amenities.HasFlag(SmartParking.Parking.Domain.Enums.LotAmenities.EvCharging);

        return new(
            lot.Id,
            lot.Code,
            lot.Name,
            lot.Address,
            lot.Description,
            lot.Latitude,
            lot.Longitude,
            lot.EntranceLatitude,
            lot.EntranceLongitude,
            lot.Status.ToString(),
            lot.StatusReason,
            lot.IsActive,
            lot.Is24Hours,
            lot.OpenTime?.ToString("HH:mm"),
            lot.CloseTime?.ToString("HH:mm"),
            lot.ContactPhone,
            lot.HeightLimitMeters,
            lot.IsCovered,
            ParkingLotFieldParser.AmenityNames(lot.Amenities),
            lot.SearchRadiusMeters,
            ParkingLotFieldParser.VehicleTypeNames(lot.SupportedVehicleTypes),
            lot.TotalFloors,
            totalCapacity,
            LotSlotStatsDto.From(slotCounts),
            AsUtc(lot.CreatedAt),
            includeAudit ? lot.CreatedBy : null,
            lot.UpdatedAt.HasValue ? AsUtc(lot.UpdatedAt.Value) : null,
            includeAudit ? lot.UpdatedBy : null,
            hourlyPrice,
            distanceMeters,
            distanceText,
            isEv,
            includeAudit ? lot.ManagerId : null,
            slotCounts.PenaltySlotCount,
            slotCounts.AvailablePenaltySlotCount);
    }

    // SQL Server datetime2 comes back as Unspecified; the values are stored in UTC
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

/// <summary>
/// Slot statistics computed from the lot's slots (SRS 3.2.1).
/// OccupancyRate = (occupied + reserved) / total * 100, one decimal; 0 when the lot has no slots.
/// </summary>
public sealed record LotSlotStatsDto(
    int Total,
    int Available,
    int Reserved,
    int Occupied,
    int Maintenance,
    int Unavailable,
    double OccupancyRate)
{
    public static LotSlotStatsDto From(LotSlotCounts c) => new(
        c.Total,
        c.Available,
        c.Reserved,
        c.Occupied,
        c.Maintenance,
        c.Unavailable,
        c.Total == 0 ? 0 : Math.Round((c.Occupied + c.Reserved) * 100.0 / c.Total, 1));
}
