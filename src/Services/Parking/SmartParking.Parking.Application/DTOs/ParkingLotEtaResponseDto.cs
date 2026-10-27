namespace SmartParking.Parking.Application.DTOs;

public class ParkingLotEtaResponseDto : TravelEstimateDto
{
    public Guid ParkingLotId { get; set; }
    public string ParkingLotName { get; set; } = string.Empty;
}
