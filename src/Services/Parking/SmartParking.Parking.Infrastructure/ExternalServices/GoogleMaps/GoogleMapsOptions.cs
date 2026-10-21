namespace SmartParking.Parking.Infrastructure.ExternalServices.GoogleMaps;

public class GoogleMapsOptions
{
    public const string SectionName = "GoogleMaps";

    public string ApiKey { get; set; } = string.Empty;
    public int CacheMinutes { get; set; } = 10;
    public bool EnableFallback { get; set; } = true;
    public string BaseUrl { get; set; } = "https://maps.googleapis.com/maps/api/distancematrix/json";
}
