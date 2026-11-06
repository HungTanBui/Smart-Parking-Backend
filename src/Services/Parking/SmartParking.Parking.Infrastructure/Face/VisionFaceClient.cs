using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Parking.Application.Features.FaceEnrollment;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Face;

public sealed class VisionFaceOptions
{
    /// <summary>Same section as the Session service uses for the plate API (VISION_BASE_URL / VISION_API_KEY).</summary>
    public const string SectionName = "VisionService";

    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// HTTP client of the vision-service face endpoints. Frames and templates are never logged. A 4xx answer with an
/// errorCode is a normal result (the frames cannot be used); a network error, timeout, 401 or 5xx means the service is
/// unavailable.
/// </summary>
public sealed class VisionFaceClient(HttpClient http, IOptions<VisionFaceOptions> options, ILogger<VisionFaceClient> logger)
    : IVisionFaceClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<VisionFaceEnrollment> EnrollAsync(
        IReadOnlyList<string> images,
        string? challenge,
        CancellationToken cancellationToken)
    {
        var (status, body) = await PostAsync<EnrollData>("api/v1/faces/enroll", new { images, challenge }, cancellationToken);
        return status == HttpStatusCode.OK && body.Data?.Template is { } template
            ? new VisionFaceEnrollment(template, body.Data.ImageCount, null, body.Message)
            : new VisionFaceEnrollment(null, 0, body.ErrorCode, body.Message);
    }

    public async Task<VisionFaceVerification> VerifyAsync(
        IReadOnlyList<string> images,
        string template,
        string? challenge,
        CancellationToken cancellationToken)
    {
        var (status, body) = await PostAsync<VerifyData>(
            "api/v1/faces/verify", new { template, images, challenge }, cancellationToken);
        if (status != HttpStatusCode.OK || body.Data == null)
        {
            return new VisionFaceVerification(false, null, false, null, body.ErrorCode);
        }

        var d = body.Data;
        return new VisionFaceVerification(d.Matched, d.Score, d.LivenessChecked, d.LivenessPassed, body.ErrorCode);
    }

    public async Task<VisionFacePose> CheckAsync(string image, CancellationToken cancellationToken)
    {
        var (status, body) = await PostAsync<CheckData>("api/v1/faces/check", new { image }, cancellationToken);
        if (status != HttpStatusCode.OK || body.Data == null)
        {
            return new VisionFacePose(false, body.ErrorCode ?? "INVALID_IMAGE", null, false, null, 0, 0, body.Message ?? string.Empty);
        }

        var d = body.Data;
        var box = d.Box is { } b ? new VisionFaceBox(b.X, b.Y, b.Width, b.Height) : null;
        return new VisionFacePose(d.FaceFound, d.Issue, d.Yaw, d.Frontal, box, d.ImageWidth, d.ImageHeight, body.Message ?? string.Empty);
    }

    private async Task<(HttpStatusCode Status, Envelope<T> Body)> PostAsync<T>(
        string path,
        object payload,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            throw new FaceServiceUnavailableException(FaceEnrollmentMessages.NotConfigured);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.BaseUrl.TrimEnd('/') + "/"), path))
        {
            Content = JsonContent.Create(payload, options: Json),
        };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Add("X-Api-Key", settings.ApiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Vision face API {Path} unreachable: {Error}", path, ex.GetType().Name);
            throw new FaceServiceUnavailableException();
        }

        using (response)
        {
            var code = (int)response.StatusCode;
            if (code is 401 or 403 or >= 500)
            {
                logger.LogWarning("Vision face API {Path} answered {Status}", path, code);
                throw new FaceServiceUnavailableException();
            }

            Envelope<T>? body;
            try
            {
                body = await response.Content.ReadFromJsonAsync<Envelope<T>>(Json, cancellationToken);
            }
            catch (JsonException)
            {
                body = null;
            }

            if (body == null)
            {
                logger.LogWarning("Vision face API {Path} returned an unreadable body ({Status})", path, code);
                throw new FaceServiceUnavailableException();
            }

            return (response.StatusCode, body);
        }
    }

    private sealed record Envelope<T>(bool Success, string? Message, string? ErrorCode, T? Data);

    private sealed record EnrollData(string? Template, int ImageCount);

    private sealed record VerifyData(bool Matched, double? Score, double Threshold, bool LivenessChecked, bool? LivenessPassed);

    private sealed record BoxData(double X, double Y, double Width, double Height);

    private sealed record CheckData(
        bool FaceFound,
        string? Issue,
        double? Yaw,
        bool Frontal,
        BoxData? Box,
        int ImageWidth,
        int ImageHeight);
}
