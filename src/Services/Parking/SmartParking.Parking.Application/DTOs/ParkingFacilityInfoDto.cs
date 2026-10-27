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
    double? Latitude = null,
    double? Longitude = null,
    int UnavailableSlots = 0
);

public record ParkingFloorSummaryDto(
    int FloorNumber,
    string Name,
    int TotalSlots,
    int AvailableSlots
);
