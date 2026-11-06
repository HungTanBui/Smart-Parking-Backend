using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Services;

public sealed class VisionServiceOptions
{
    public const string SectionName = "VisionService";
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}

/// <summary>Reads registration certificates through the vision service without logging certificate data.</summary>
public sealed class VisionRegistrationClient(HttpClient http, IOptions<VisionServiceOptions> options, ILogger<VisionRegistrationClient> logger) : IOcrService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Sends an image to the vision service and maps the four fields.</summary>
    /// <param name="imageBytes">The image bytes.</param>
    /// <param name="fileName">The original file name, which is not sent.</param>
    /// <param name="ct">The caller's cancellation token.</param>
    /// <returns>The extracted values or null when the image is unreadable.</returns>
    public async Task<OcrVehicleResult?> ExtractCertificateAsync(byte[] imageBytes, string fileName, CancellationToken ct = default)
    {
        var settings = options.Value;
        if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            logger.LogWarning("VisionService:BaseUrl is not set (VISION_BASE_URL), registration OCR is unavailable");
            throw new OcrServiceUnavailableException();
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "/api/v1/registrations/read"))
            {
                Content = JsonContent.Create(new { image = Convert.ToBase64String(imageBytes) }, options: Json)
            };
            if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                request.Headers.Add("X-Api-Key", settings.ApiKey);
            using var response = await http.SendAsync(request, ct);
            logger.LogInformation("Vision registration response status {Status}", (int)response.StatusCode);
            if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.BadRequest)
            {
                // 401 = VISION_API_KEY differs from the vision-service's key; 404 = an old vision-service without the endpoint.
                logger.LogWarning("Vision registration service at {BaseUrl} answered {Status}", baseUri, (int)response.StatusCode);
                throw new OcrServiceUnavailableException();
            }

            var body = await response.Content.ReadFromJsonAsync<Envelope>(Json, ct);
            if (response.StatusCode == HttpStatusCode.BadRequest && body is { Success: false, Data: null } &&
                body.ErrorCode is "INVALID_IMAGE" or "REGISTRATION_UNREADABLE")
                return null;
            if (response.StatusCode != HttpStatusCode.OK || body is not { Success: true, Data.Fields: not null })
                throw new OcrServiceUnavailableException();

            var data = body.Data;
            var fields = data.Fields;
            if (fields.Plate is null || fields.Brand is null || fields.ModelCode is null || fields.Color is null)
                throw new OcrServiceUnavailableException();
            var review = new List<string>();
            if (data.Plate is null || fields.Plate.NeedsReview) review.Add("licensePlate");
            if (data.Brand is null || fields.Brand.NeedsReview) review.Add("vehicleBrand");
            if (data.ModelCode is null || fields.ModelCode.NeedsReview) review.Add("vehicleModel");
            if (data.Color is null || fields.Color.NeedsReview) review.Add("vehicleColor");
            logger.LogInformation("Vision registration returned {FieldCount} populated fields", 4 - new[] { data.Plate, data.Brand, data.ModelCode, data.Color }.Count(x => x is null));
            return new OcrVehicleResult(data.Plate, data.Brand, data.ModelCode, data.Color, review);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or IOException ||
                                   ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            // No certificate data here: only where we called and why it failed (e.g. nothing listening on the port).
            logger.LogWarning("Vision registration service unreachable at {BaseUrl}: {Error}", baseUri, ex.Message);
            throw new OcrServiceUnavailableException();
        }
    }

    private sealed class Envelope
    {
        [JsonRequired] public bool Success { get; set; }
        public string? ErrorCode { get; set; }
        [JsonRequired] public RegistrationData? Data { get; set; }
    }
    private sealed class RegistrationData
    {
        [JsonRequired] public string? Plate { get; set; }
        [JsonRequired] public string? Brand { get; set; }
        [JsonRequired] public string? ModelCode { get; set; }
        [JsonRequired] public string? Color { get; set; }
        [JsonRequired] public FieldSet? Fields { get; set; }
    }
    private sealed class FieldSet
    {
        public Field? Plate { get; set; }
        public Field? Brand { get; set; }
        public Field? ModelCode { get; set; }
        public Field? Color { get; set; }
    }
    private sealed class Field
    {
        [JsonRequired] public bool NeedsReview { get; set; }
    }
}
