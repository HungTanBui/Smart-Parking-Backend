namespace SmartParking.Parking.Infrastructure.ExternalServices.GoongMaps;

public class GoongMapsOptions
{
    public const string SectionName = "GoongMaps";

    /// <summary>REST API key lấy tại https://account.goong.io (KHÔNG phải Maptiles key).</summary>
    public string ApiKey { get; set; } = string.Empty;
    public int CacheMinutes { get; set; } = 10;
    public bool EnableFallback { get; set; } = true;
    public string BaseUrl { get; set; } = "https://rsapi.goong.io/DistanceMatrix";
}
