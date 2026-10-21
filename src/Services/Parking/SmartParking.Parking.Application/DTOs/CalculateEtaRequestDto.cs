namespace SmartParking.Parking.Application.DTOs;

public class CalculateEtaRequestDto
{
    public double OriginLatitude { get; set; }
    public double OriginLongitude { get; set; }
    public double DestinationLatitude { get; set; }
    public double DestinationLongitude { get; set; }
    public string? Mode { get; set; } = "driving";
}
