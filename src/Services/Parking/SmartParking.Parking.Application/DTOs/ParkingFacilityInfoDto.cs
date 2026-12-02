using System.Text.Json.Serialization;

namespace SmartParking.Parking.Application.DTOs;

public record ParkingFacilityInfoDto(
    Guid Id,
    string Code,
    string Name,
    string Address,
    int TotalFloors,
    int TotalCapacity,
    int AvailableSlots,
    int OccupiedSlots,
    int ReservedSlots,
    int MaintenanceSlots,
    float Width,
    float Depth,
    float FloorHeight,
    IEnumerable<ParkingFloorSummaryDto> Floors,
    // The lot API already returns the coordinates; no client reads them here
    [property: JsonIgnore] double? Latitude = null,
    [property: JsonIgnore] double? Longitude = null,
    int UnavailableSlots = 0,
    int PenaltySlotCount = 0,
    int AvailablePenaltySlotCount = 0
);

public record ParkingFloorSummaryDto(
    int FloorNumber,
    string Name,
    int TotalSlots,
    int AvailableSlots
);
