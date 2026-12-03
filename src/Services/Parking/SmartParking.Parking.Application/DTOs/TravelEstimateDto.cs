using System.Text.Json.Serialization;

namespace SmartParking.Parking.Application.DTOs;

public class CoordinatesDto
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    public CoordinatesDto() { }

    public CoordinatesDto(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }
}

public class DistanceDto
{
    public int Meters { get; set; }
    public string Text { get; set; } = string.Empty;

    public DistanceDto() { }

    public DistanceDto(int meters, string text)
    {
        Meters = meters;
        Text = text;
    }
}

public class DurationDto
{
    public int Seconds { get; set; }
    public string Text { get; set; } = string.Empty;

    public DurationDto() { }

    public DurationDto(int seconds, string text)
    {
        Seconds = seconds;
        Text = text;
    }
}

public class TravelEstimateDto
{
    // Echo/diagnostic fields stay for internal callers; clients (FE, Navi) only read distance, duration, travelMode, isFallback.
    [JsonIgnore]
    public CoordinatesDto? OriginCoordinates { get; set; }
    [JsonIgnore]
    public CoordinatesDto? DestinationCoordinates { get; set; }
    [JsonIgnore]
    public string OriginAddress { get; set; } = string.Empty;
    [JsonIgnore]
    public string DestinationAddress { get; set; } = string.Empty;
    public DistanceDto Distance { get; set; } = new();
    public DurationDto Duration { get; set; } = new();
    public DurationDto? DurationInTraffic { get; set; }
    public string TravelMode { get; set; } = "driving";
    [JsonIgnore]
    public string Status { get; set; } = "OK";
    public bool IsFallback { get; set; }
    [JsonIgnore]
    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;
}
