using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Parking.Application.Common.Interfaces.Services;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Infrastructure.ExternalServices.GoogleMaps;

/// <summary>
/// Tính ETA bằng Google Maps Distance Matrix API.
/// Implement <see cref="ITravelEstimateService"/> với cơ chế bộ đệm Geo-bucket và tự động Fallback Haversine.
/// </summary>
public class GoogleMapsService : ITravelEstimateService
{
    private readonly HttpClient _httpClient;
    private readonly GoogleMapsOptions _options;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<GoogleMapsService> _logger;

    public GoogleMapsService(
        HttpClient httpClient,
        IOptions<GoogleMapsOptions> options,
        IMemoryCache memoryCache,
        ILogger<GoogleMapsService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    /// <summary>
    /// Ước tính quãng đường và thời gian di chuyển giữa hai tọa độ địa lý thông qua Google Maps Distance Matrix API.
    /// Tự động tra cứu trong MemoryCache và chuyển sang thuật toán Haversine nếu xảy ra sự cố.
    /// </summary>
    public async Task<TravelEstimateDto> GetTravelEstimateAsync(
        double originLat,
        double originLng,
        double destLat,
        double destLng,
        string mode = "driving",
        CancellationToken cancellationToken = default)
    {
        var normalizedMode = NormalizeTravelMode(mode);

        // 1. Caching: Geo-bucket toạ độ làm tròn 3 chữ số thập phân (~110m)
        var cacheKey = $"parking:eta:{Math.Round(originLat, 3)}:{Math.Round(originLng, 3)}:{Math.Round(destLat, 3)}:{Math.Round(destLng, 3)}:{normalizedMode}";

        if (_memoryCache.TryGetValue(cacheKey, out TravelEstimateDto? cachedEstimate) && cachedEstimate != null)
        {
            _logger.LogDebug("Cache HIT cho ETA: {CacheKey}", cacheKey);
            return cachedEstimate;
        }

        // 2. Kiểm tra nếu toạ độ xuất phát và đích trùng nhau (< 10m)
        if (Math.Abs(originLat - destLat) < 0.0001 && Math.Abs(originLng - destLng) < 0.0001)
        {
            var zeroResult = new TravelEstimateDto
            {
                OriginCoordinates = new CoordinatesDto(originLat, originLng),
                DestinationCoordinates = new CoordinatesDto(destLat, destLng),
                OriginAddress = $"{originLat:F4}, {originLng:F4}",
                DestinationAddress = $"{destLat:F4}, {destLng:F4}",
                Distance = new DistanceDto(0, "0 m"),
                Duration = new DurationDto(0, "0 phút"),
                TravelMode = normalizedMode,
                Status = "OK",
                IsFallback = false,
                CalculatedAt = DateTime.UtcNow
            };
            return zeroResult;
        }

        // 3. Nếu chưa cấu hình Google Maps API Key -> Sử dụng Fallback Haversine
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            _logger.LogInformation("Google Maps API Key chưa được cấu hình. Sử dụng thuật toán dự phòng Haversine.");
            var fallback = CalculateHaversineEstimate(originLat, originLng, destLat, destLng, normalizedMode);
            SaveToCache(cacheKey, fallback);
            return fallback;
        }

        // 4. Gọi Google Distance Matrix API
        try
        {
            var googleMode = MapToGoogleTravelMode(normalizedMode);
            var originStr = $"{originLat.ToString(CultureInfo.InvariantCulture)},{originLng.ToString(CultureInfo.InvariantCulture)}";
            var destStr = $"{destLat.ToString(CultureInfo.InvariantCulture)},{destLng.ToString(CultureInfo.InvariantCulture)}";

            var requestUrl = $"{_options.BaseUrl}?origins={originStr}&destinations={destStr}&mode={googleMode}&language=vi&key={_options.ApiKey}";

            using var response = await _httpClient.GetAsync(requestUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Google Maps API trả về HTTP Status Code {StatusCode}.", response.StatusCode);
                if (_options.EnableFallback)
                {
                    var fallback = CalculateHaversineEstimate(originLat, originLng, destLat, destLng, normalizedMode);
                    SaveToCache(cacheKey, fallback);
                    return fallback;
                }
            }

            var jsonContent = await response.Content.ReadAsStringAsync(cancellationToken);
            var matrixResponse = JsonSerializer.Deserialize<GoogleDistanceMatrixApiResponse>(jsonContent, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (matrixResponse != null && matrixResponse.Status == "OK" && matrixResponse.Rows?.Count > 0)
            {
                var element = matrixResponse.Rows[0].Elements?.FirstOrDefault();
                if (element != null && element.Status == "OK" && element.Distance != null && element.Duration != null)
                {
                    var result = new TravelEstimateDto
                    {
                        OriginCoordinates = new CoordinatesDto(originLat, originLng),
                        DestinationCoordinates = new CoordinatesDto(destLat, destLng),
                        OriginAddress = matrixResponse.OriginAddresses?.FirstOrDefault() ?? $"{originLat:F4}, {originLng:F4}",
                        DestinationAddress = matrixResponse.DestinationAddresses?.FirstOrDefault() ?? $"{destLat:F4}, {destLng:F4}",
                        Distance = new DistanceDto(element.Distance.Value, element.Distance.Text ?? $"{element.Distance.Value} m"),
                        Duration = new DurationDto(element.Duration.Value, element.Duration.Text ?? $"{element.Duration.Value / 60} phút"),
                        DurationInTraffic = element.DurationInTraffic != null 
                            ? new DurationDto(element.DurationInTraffic.Value, element.DurationInTraffic.Text ?? string.Empty) 
                            : null,
                        TravelMode = normalizedMode,
                        Status = "OK",
                        IsFallback = false,
                        CalculatedAt = DateTime.UtcNow
                    };

                    SaveToCache(cacheKey, result);
                    return result;
                }
            }

            _logger.LogWarning("Google Maps API không trả về phần tử hợp lệ (Status: {Status}). Kích hoạt Fallback.", matrixResponse?.Status);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi xảy ra khi gọi Google Maps API: {Message}. Kích hoạt Fallback.", ex.Message);
        }

        // 5. Fallback khi có lỗi từ Google API hoặc lỗi mạng
        if (_options.EnableFallback)
        {
            var fallback = CalculateHaversineEstimate(originLat, originLng, destLat, destLng, normalizedMode);
            SaveToCache(cacheKey, fallback);
            return fallback;
        }

        throw new InvalidOperationException("Không thể ước tính thời gian di chuyển từ Google Maps API và tính năng Fallback đang bị tắt.");
    }

    private void SaveToCache(string cacheKey, TravelEstimateDto data)
    {
        var cacheMinutes = _options.CacheMinutes > 0 ? _options.CacheMinutes : 10;
        _memoryCache.Set(cacheKey, data, TimeSpan.FromMinutes(cacheMinutes));
    }

    /// <summary>
    /// Tính toán khoảng cách và thời gian di chuyển bằng công thức Haversine nội bộ kết hợp hệ số quanh co đường phố.
    /// </summary>
    public static TravelEstimateDto CalculateHaversineEstimate(
        double originLat,
        double originLng,
        double destLat,
        double destLng,
        string mode)
    {
        const double EarthRadiusMeters = 6371000.0;
        const double UrbanRoutingFactor = 1.35; // Hệ số quanh co đường phố đô thị thực tế

        double dLat = ToRadians(destLat - originLat);
        double dLng = ToRadians(destLng - originLng);

        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(ToRadians(originLat)) * Math.Cos(ToRadians(destLat)) *
                   Math.Sin(dLng / 2) * Math.Sin(dLng / 2);

        double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        double straightDistance = EarthRadiusMeters * c;

        // Khoảng cách ước tính theo đường phố
        int distanceMeters = (int)Math.Round(straightDistance * UrbanRoutingFactor);

        // Vận tốc trung bình trong nội đô theo phương tiện
        double speedMps = mode switch
        {
            "walking" => 1.25,        // 4.5 km/h
            "bicycling" => 4.17,      // 15 km/h
            "transit" => 5.56,        // 20 km/h
            "motorcycle" => 8.89,     // 32 km/h
            _ => 8.33                 // 30 km/h (driving)
        };

        int durationSeconds = distanceMeters > 0 
            ? Math.Max(60, (int)Math.Round(distanceMeters / speedMps))
            : 0;

        string distanceText = distanceMeters < 1000 
            ? $"{distanceMeters} m" 
            : $"≈ {(distanceMeters / 1000.0):F1} km";

        string durationText = FormatDuration(durationSeconds);

        return new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(originLat, originLng),
            DestinationCoordinates = new CoordinatesDto(destLat, destLng),
            OriginAddress = $"{originLat:F4}, {originLng:F4}",
            DestinationAddress = $"{destLat:F4}, {destLng:F4}",
            Distance = new DistanceDto(distanceMeters, distanceText),
            Duration = new DurationDto(durationSeconds, durationText),
            DurationInTraffic = null,
            TravelMode = mode,
            Status = "FALLBACK_ESTIMATE",
            IsFallback = true,
            CalculatedAt = DateTime.UtcNow
        };
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;

    private static string FormatDuration(int seconds)
    {
        if (seconds <= 60) return "1 phút";
        int minutes = seconds / 60;
        if (minutes < 60) return $"{minutes} phút";

        int hours = minutes / 60;
        int remainingMinutes = minutes % 60;
        return remainingMinutes > 0 ? $"{hours} giờ {remainingMinutes} phút" : $"{hours} giờ";
    }

    private static string NormalizeTravelMode(string mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return "driving";
        var lower = mode.Trim().ToLowerInvariant();
        return lower switch
        {
            "motorcycle" => "motorcycle",
            "walking" => "walking",
            "bicycling" => "bicycling",
            "transit" => "transit",
            _ => "driving"
        };
    }

    private static string MapToGoogleTravelMode(string mode)
    {
        // Google Distance Matrix API hỗ trợ: driving, walking, bicycling, transit
        // Motorcycle được map sang driving
        return mode switch
        {
            "walking" => "walking",
            "bicycling" => "bicycling",
            "transit" => "transit",
            _ => "driving"
        };
    }
}

#region Google Maps API Json Response Models

public class GoogleDistanceMatrixApiResponse
{
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("origin_addresses")]
    public List<string>? OriginAddresses { get; set; }

    [JsonPropertyName("destination_addresses")]
    public List<string>? DestinationAddresses { get; set; }

    [JsonPropertyName("rows")]
    public List<GoogleDistanceMatrixRow>? Rows { get; set; }
}

public class GoogleDistanceMatrixRow
{
    [JsonPropertyName("elements")]
    public List<GoogleDistanceMatrixElement>? Elements { get; set; }
}

public class GoogleDistanceMatrixElement
{
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("distance")]
    public GoogleDistanceMatrixValueText? Distance { get; set; }

    [JsonPropertyName("duration")]
    public GoogleDistanceMatrixValueText? Duration { get; set; }

    [JsonPropertyName("duration_in_traffic")]
    public GoogleDistanceMatrixValueText? DurationInTraffic { get; set; }
}

public class GoogleDistanceMatrixValueText
{
    [JsonPropertyName("value")]
    public int Value { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }
}

#endregion
