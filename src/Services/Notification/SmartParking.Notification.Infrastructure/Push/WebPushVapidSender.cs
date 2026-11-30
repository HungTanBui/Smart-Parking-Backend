using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Infrastructure.Push;

/// <summary>
/// Sends RFC 8291/8292 encrypted Web Push notifications with VAPID ES256 authentication over HTTP.
/// </summary>
public class WebPushVapidSender : IPushSender
{
    private readonly HttpClient _httpClient;
    private readonly PushConfigurationProvider _configProvider;
    private readonly TimeProvider _clock;
    private readonly ILogger<WebPushVapidSender> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="WebPushVapidSender"/>.
    /// </summary>
    /// <param name="httpClient">HTTP client for push service delivery.</param>
    /// <param name="configProvider">VAPID configuration provider.</param>
    /// <param name="clock">System clock.</param>
    /// <param name="logger">Logger.</param>
    public WebPushVapidSender(
        HttpClient httpClient,
        PushConfigurationProvider configProvider,
        TimeProvider clock,
        ILogger<WebPushVapidSender> logger)
    {
        _httpClient = httpClient;
        _configProvider = configProvider;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    public PushPlatform Platform => PushPlatform.WebPush;

    /// <inheritdoc />
    public bool IsConfigured => _configProvider.IsConfigured;

    /// <inheritdoc />
    public async Task<PushDeliveryOutcome> SendAsync(
        UserPushDevice device,
        PushMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return PushDeliveryOutcome.Skipped;
        }

        if (!PushEndpointValidator.IsValidWebPushEndpoint(device.EndpointOrToken) ||
            string.IsNullOrWhiteSpace(device.P256dh) ||
            string.IsNullOrWhiteSpace(device.Auth))
        {
            return PushDeliveryOutcome.InvalidSubscription;
        }

        try
        {
            var endpointUri = new Uri(device.EndpointOrToken, UriKind.Absolute);
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                notificationId = message.NotificationId,
                title = message.Title,
                body = message.Body,
                linkUrl = message.LinkUrl,
                category = message.Category,
                priority = message.Priority.ToString()
            });

            var encrypted = WebPushCrypto.EncryptAes128Gcm(device.P256dh, device.Auth, payload);
            var jwt = WebPushCrypto.CreateVapidJwt(
                endpointUri,
                _configProvider.Subject,
                _configProvider.PublicKey!,
                _configProvider.PrivateKey!,
                _clock.GetUtcNow());

            using var request = new HttpRequestMessage(HttpMethod.Post, endpointUri);
            request.Content = new ByteArrayContent(encrypted);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            request.Content.Headers.ContentEncoding.Add("aes128gcm");
            request.Headers.TryAddWithoutValidation("Authorization", $"vapid t={jwt}, k={_configProvider.PublicKey}");
            request.Headers.TryAddWithoutValidation("TTL", "3600");
            request.Headers.TryAddWithoutValidation("Urgency", message.Priority == NotificationPriority.High ? "high" : "normal");

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return PushDeliveryOutcome.Sent;
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return PushDeliveryOutcome.InvalidSubscription;
            }

            _logger.LogWarning(
                "Web Push delivery returned HTTP {StatusCode} for notification {NotificationId} and device {DeviceId}",
                (int)response.StatusCode,
                message.NotificationId,
                device.Id);
            return PushDeliveryOutcome.TransientFailure;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Web Push delivery failed with {ErrorType} for notification {NotificationId} and device {DeviceId}",
                ex.GetType().Name,
                message.NotificationId,
                device.Id);
            return PushDeliveryOutcome.TransientFailure;
        }
    }
}
