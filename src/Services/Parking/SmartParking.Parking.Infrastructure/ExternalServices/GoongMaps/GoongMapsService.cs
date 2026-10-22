using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Parking.Application.Common.Interfaces.Services;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Infrastructure.ExternalServices.GoogleMaps;

namespace SmartParking.Parking.Infrastructure.ExternalServices.GoongMaps;

/// <summary>
/// Tính ETA bằng Goong Distance Matrix API (thay thế Google Maps, có gói miễn phí).
/// Implement <see cref="ITravelEstimateService"/> nên tầng Application không cần biết provider là gì.
/// </summary>
public class GoongMapsService : ITravelEstimateService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _httpClient;
    private readonly GoongMapsOptions _options;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<GoongMapsService> _logger;

    public GoongMapsService(
        HttpClient httpClient,
        IOptions<GoongMapsOptions> options,
        IMemoryCache memoryCache,
        ILogger<GoongMapsService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    /// <summary>
    /// Ước tính quãng đường và thời gian di chuyển giữa hai tọa độ địa lý thông qua Goong Distance Matrix API.
    /// Áp dụng bộ đệm Geo-bucket và tự động kích hoạt thuật toán Haversine fallback khi cần.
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

        // 1. Cache theo geo-bucket (~110m)
        var cacheKey = $"parking:eta:goong:{Math.Round(originLat, 3)}:{Math.Round(originLng, 3)}:{Math.Round(destLat, 3)}:{Math.Round(destLng, 3)}:{normalizedMode}";
        if (_memoryCache.TryGetValue(cacheKey, out TravelEstimateDto? cached) && cached != null)
        {
            _logger.LogDebug("Cache HIT cho ETA (Goong): {CacheKey}", cacheKey);
            return cached;
        }

        // 2. Hai điểm trùng nhau (< 10m)
        if (Math.Abs(originLat - destLat) < 0.0001 && Math.Abs(originLng - destLng) < 0.0001)
        {
            return new TravelEstimateDto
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
        }

        // 3. Chưa có key, hoặc Goong không hỗ trợ đi bộ / phương tiện công cộng -> Haversine
        var goongVehicle = MapToGoongVehicle(normalizedMode);
        if (string.IsNullOrWhiteSpace(_options.ApiKey) || goongVehicle == null)
        {
            return Fallback(cacheKey, originLat, originLng, destLat, destLng, normalizedMode);
        }

        // 4. Gọi Goong Distance Matrix API
        try
        {
            var originStr = $"{originLat.ToString(CultureInfo.InvariantCulture)},{originLng.ToString(CultureInfo.InvariantCulture)}";
            var destStr = $"{destLat.ToString(CultureInfo.InvariantCulture)},{destLng.ToString(CultureInfo.InvariantCulture)}";
            var requestUrl = $"{_options.BaseUrl}?origins={originStr}&destinations={destStr}&vehicle={goongVehicle}&api_key={Uri.EscapeDataString(_options.ApiKey)}";

            using var response = await _httpClient.GetAsync(requestUrl, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                var matrix = JsonSerializer.Deserialize<GoongDistanceMatrixResponse>(json, JsonOptions);
                var element = matrix?.Rows?.FirstOrDefault()?.Elements?.FirstOrDefault();

                if (element is { Status: "OK", Distance: not null, Duration: not null })
                {
                    var result = new TravelEstimateDto
                    {
                        OriginCoordinates = new CoordinatesDto(originLat, originLng),
                        DestinationCoordinates = new CoordinatesDto(destLat, destLng),
                        OriginAddress = $"{originLat:F4}, {originLng:F4}",
                        DestinationAddress = $"{destLat:F4}, {destLng:F4}",
                        Distance = new DistanceDto(element.Distance.Value, element.Distance.Text ?? $"{element.Distance.Value} m"),
                        Duration = new DurationDto(element.Duration.Value, element.Duration.Text ?? $"{element.Duration.Value / 60} phút"),
                        DurationInTraffic = null,
                        TravelMode = normalizedMode,
                        Status = "OK",
                        IsFallback = false,
                        CalculatedAt = DateTime.UtcNow
                    };

                    SaveToCache(cacheKey, result);
                    return result;
                }

                _logger.LogWarning("Goong API không trả về phần tử hợp lệ (Status: {Status}).", element?.Status);
            }
            else
            {
                _logger.LogWarning("Goong API trả về HTTP {StatusCode}.", response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Lỗi khi gọi Goong API: {Message}.", ex.Message);
        }

        // 5. Fallback khi lỗi
        if (_options.EnableFallback)
        {
            return Fallback(cacheKey, originLat, originLng, destLat, destLng, normalizedMode);
        }

        throw new InvalidOperationException("Không thể ước tính thời gian di chuyển từ Goong API và tính năng Fallback đang bị tắt.");
    }

    private TravelEstimateDto Fallback(string cacheKey, double oLat, double oLng, double dLat, double dLng, string mode)
    {
        var fallback = GoogleMapsService.CalculateHaversineEstimate(oLat, oLng, dLat, dLng, mode);
        SaveToCache(cacheKey, fallback);
        return fallback;
    }

    private void SaveToCache(string cacheKey, TravelEstimateDto data)
    {
        var cacheMinutes = _options.CacheMinutes > 0 ? _options.CacheMinutes : 10;
        _memoryCache.Set(cacheKey, data, TimeSpan.FromMinutes(cacheMinutes));
    }

    private static string NormalizeTravelMode(string mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return "driving";
        return mode.Trim().ToLowerInvariant() switch
        {
            "motorcycle" => "motorcycle",
            "walking" => "walking",
            "bicycling" => "bicycling",
            "transit" => "transit",
            _ => "driving"
        };
    }

    /// <summary>
    /// Goong hỗ trợ: car, bike (xe máy/xe 2 bánh), taxi, truck, hd.
    /// Trả về null nếu không hỗ trợ (walking/transit) để dùng Haversine.
    /// </summary>
    private static string? MapToGoongVehicle(string mode) => mode switch
    {
        "driving" => "car",
        "motorcycle" => "bike",
        "bicycling" => "bike",
        _ => null
    };
}

#region Goong API Json Response Models

public class GoongDistanceMatrixResponse
{
    [JsonPropertyName("rows")]
    public List<GoongDistanceMatrixRow>? Rows { get; set; }
}

public class GoongDistanceMatrixRow
{
    [JsonPropertyName("elements")]
    public List<GoongDistanceMatrixElement>? Elements { get; set; }
}

public class GoongDistanceMatrixElement
{
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("distance")]
    public GoongValueText? Distance { get; set; }

    [JsonPropertyName("duration")]
    public GoongValueText? Duration { get; set; }
}

public class GoongValueText
{
    [JsonPropertyName("value")]
    public int Value { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }
}

#endregion
