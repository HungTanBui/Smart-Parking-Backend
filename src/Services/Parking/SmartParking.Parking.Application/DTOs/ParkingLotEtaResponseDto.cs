using System.Text.Json.Serialization;

namespace SmartParking.Parking.Application.DTOs;

public class ParkingLotEtaResponseDto : TravelEstimateDto
{
    [JsonIgnore]
    public Guid ParkingLotId { get; set; }
    [JsonIgnore]
    public string ParkingLotName { get; set; } = string.Empty;
}
