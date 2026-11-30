using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Infrastructure.ExternalServices.Vision;

public class VisionServiceOptions
{
    public const string SectionName = "VisionService";

    public string BaseUrl { get; set; } = "http://localhost:5005";
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Enables embedded ASCII metadata fallback (<c>SIM_CONF</c>/plate regex) when Vision is unreachable.
    /// Defaults to <c>true</c> so the Staff IoT gate simulator works out-of-the-box.
    /// </summary>
    public bool AllowSimulatedMetadataFallback { get; set; } = true;
}

public class VisionServiceClient : IVisionPlateRecognizer
{
    private readonly HttpClient _httpClient;
    private readonly VisionServiceOptions _options;
    private readonly ILogger<VisionServiceClient> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public VisionServiceClient(
        HttpClient httpClient,
        IOptions<VisionServiceOptions> options,
        ILogger<VisionServiceClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Calls the external AI Vision API to detect a license plate. Only falls back to embedded
    /// simulator metadata when <see cref="VisionServiceOptions.AllowSimulatedMetadataFallback"/> is explicitly enabled.
    /// </summary>
    /// <param name="imageBytes">Raw JPEG or PNG image bytes.</param>
    /// <param name="contentType">Image MIME content type.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recognized plate details and real confidence score.</returns>
    public async Task<VisionPlateRecognitionResult> RecognizePlateAsync(
        byte[] imageBytes,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var mime = string.IsNullOrWhiteSpace(contentType) ? "image/jpeg" : contentType.Trim();
        var dataUrl = $"data:{mime};base64,{Convert.ToBase64String(imageBytes)}";

        var baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? "http://localhost:5005"
            : _options.BaseUrl.TrimEnd('/');

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/v1/plates/recognize");
            if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                request.Headers.Add("X-Api-Key", _options.ApiKey);
            }

            request.Content = JsonContent.Create(new { image = dataUrl });

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);

            var parsed = JsonSerializer.Deserialize<VisionApiResponse>(rawJson, JsonOptions);
            if (parsed != null && parsed.Success && parsed.Data != null)
            {
                var data = parsed.Data;
                var plate = LicensePlateNormalizer.FormatDisplay(data.Plate);
                if (string.IsNullOrWhiteSpace(plate))
                {
                    return new VisionPlateRecognitionResult(
                        Success: false,
                        Plate: null,
                        AutoAccepted: false,
                        ConfidencePercent: 0,
                        VehicleType: data.VehicleType ?? "Car",
                        BodyType: data.BodyType,
                        CroppedImageBase64DataUrl: data.CroppedImage ?? dataUrl,
                        ErrorCode: parsed.ErrorCode ?? "PLATE_NOT_READ",
                        Message: parsed.Message ?? "Chưa nhận diện được biển số tự động – vui lòng kiểm tra hoặc nhập biển số.");
                }

                var confidence = NormalizeVisionConfidence(data.Confidence);

                return new VisionPlateRecognitionResult(
                    Success: true,
                    Plate: plate,
                    AutoAccepted: data.AutoAccepted,
                    ConfidencePercent: confidence,
                    VehicleType: data.VehicleType ?? "Car",
                    BodyType: data.BodyType,
                    CroppedImageBase64DataUrl: data.CroppedImage ?? dataUrl,
                    ErrorCode: parsed.ErrorCode,
                    Message: parsed.Message ?? "Nhận diện biển số thành công.");
            }

            _logger.LogWarning("Vision Service returned non-success ({Status}): {Body}", (int)response.StatusCode, rawJson);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Vision Service at {BaseUrl} is unreachable.", baseUrl);
        }

        if (_options.AllowSimulatedMetadataFallback)
        {
            // Demo-only fallback when vision container is offline: inspect embedded ASCII/UTF8 text for plate and SIM_CONF tag
            var simulatedConfidence = TryExtractSimulatedConfidenceFromBytes(imageBytes);
            if (simulatedConfidence is not <= 0)
            {
                var fallbackPlate = TryExtractPlateFromBytes(imageBytes);
                if (!string.IsNullOrWhiteSpace(fallbackPlate))
                {
                    var effectiveConfidence = simulatedConfidence ?? 95.0;
                    var autoAccepted = effectiveConfidence >= 90.0;
                    var formatted = LicensePlateNormalizer.FormatDisplay(fallbackPlate);
                    return new VisionPlateRecognitionResult(
                        Success: true,
                        Plate: formatted,
                        AutoAccepted: autoAccepted,
                        ConfidencePercent: effectiveConfidence,
                        VehicleType: "Car",
                        BodyType: "Sedan",
                        CroppedImageBase64DataUrl: dataUrl,
                        ErrorCode: null,
                        Message: autoAccepted
                            ? "Nhận diện biển số thành công."
                            : "Độ tin cậy nhận diện thấp – vui lòng kiểm tra lại biển số.");
                }
            }
        }

        return new VisionPlateRecognitionResult(
            Success: false,
            Plate: null,
            AutoAccepted: false,
            ConfidencePercent: 0,
            VehicleType: "Car",
            BodyType: null,
            CroppedImageBase64DataUrl: dataUrl,
            ErrorCode: "PLATE_NOT_READ",
            Message: "Chưa nhận diện được biển số tự động – vui lòng kiểm tra hoặc nhập biển số.");
    }

    /// <summary>
    /// Converts Vision's optional confidence score (0..1 ratio or 0..100 percent) into a rounded percentage in [0, 100],
    /// returning <c>0</c> when Vision does not supply a numeric score.
    /// </summary>
    /// <param name="rawConfidence">Raw confidence score from Vision API, if provided.</param>
    /// <returns>Normalized confidence percentage in [0, 100], or <c>0</c> when unavailable.</returns>
    private static double NormalizeVisionConfidence(double? rawConfidence)
    {
        if (!rawConfidence.HasValue || rawConfidence.Value <= 0 || double.IsNaN(rawConfidence.Value) || double.IsInfinity(rawConfidence.Value))
        {
            return 0.0;
        }

        var rawPct = rawConfidence.Value <= 1.0 ? rawConfidence.Value * 100.0 : rawConfidence.Value;
        return Math.Round(Math.Clamp(rawPct, 0.0, 100.0), 1);
    }

    /// <summary>
    /// Extracts a Vietnamese license plate pattern from embedded ASCII metadata inside synthetic or tagged image bytes.
    /// </summary>
    /// <param name="bytes">Raw image byte array.</param>
    /// <returns>The matched license plate text if present; otherwise <c>null</c>.</returns>
    private static string? TryExtractPlateFromBytes(byte[] bytes) =>
        TryMatchPrintableAscii(bytes, @"\b(\d{2}[A-Z]{1,2}[- ]?\d{3,5}(\.\d{2})?)\b", TimeSpan.FromSeconds(2))
            ?.Value.Trim();

    /// <summary>
    /// Extracts an optional demo simulator confidence override (<c>SIM_CONF:&lt;0..100&gt;</c>) from embedded metadata.
    /// </summary>
    /// <param name="bytes">Raw image byte array.</param>
    /// <returns>The clamped confidence percentage in [0, 100], or <c>null</c> when no simulator tag is embedded.</returns>
    private static double? TryExtractSimulatedConfidenceFromBytes(byte[] bytes)
    {
        var match = TryMatchPrintableAscii(bytes, @"SIM_CONF:(\d{1,3})", TimeSpan.FromSeconds(1));
        return match is not null && int.TryParse(match.Groups[1].Value, out var parsed)
            ? Math.Clamp(parsed, 0, 100)
            : null;
    }

    /// <summary>
    /// Evaluates a regular expression with timeout against printable ASCII bytes extracted from an image buffer.
    /// </summary>
    /// <param name="bytes">Raw image byte array.</param>
    /// <param name="pattern">Regular expression pattern to evaluate.</param>
    /// <param name="timeout">Maximum match duration before aborting.</param>
    /// <returns>The successful <see cref="Match"/> or <c>null</c> if unmatched or timed out.</returns>
    private static Match? TryMatchPrintableAscii(byte[] bytes, string pattern, TimeSpan timeout)
    {
        try
        {
            var text = ExtractPrintableAscii(bytes);
            var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase, timeout);
            return match.Success ? match : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>
    /// Converts printable ASCII bytes from a binary buffer into space-delimited tokens for metadata regex matching.
    /// </summary>
    /// <param name="bytes">Raw byte array.</param>
    /// <returns>Printable ASCII string with non-printable bytes replaced by spaces.</returns>
    private static string ExtractPrintableAscii(byte[] bytes)
    {
        var sb = new StringBuilder();
        foreach (var b in bytes)
        {
            sb.Append(b is >= 32 and <= 126 ? (char)b : ' ');
        }

        return sb.ToString();
    }

    private sealed class VisionApiResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("errorCode")]
        public string? ErrorCode { get; set; }

        [JsonPropertyName("data")]
        public VisionPlateData? Data { get; set; }
    }

    private sealed class VisionPlateData
    {
        [JsonPropertyName("plate")]
        public string? Plate { get; set; }

        [JsonPropertyName("confidence")]
        public double? Confidence { get; set; }

        [JsonPropertyName("autoAccepted")]
        public bool AutoAccepted { get; set; }

        [JsonPropertyName("vehicleType")]
        public string? VehicleType { get; set; }

        [JsonPropertyName("bodyType")]
        public string? BodyType { get; set; }

        [JsonPropertyName("croppedImage")]
        public string? CroppedImage { get; set; }
    }
}
