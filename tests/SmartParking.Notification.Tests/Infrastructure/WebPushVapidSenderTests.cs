using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Infrastructure.Push;

namespace SmartParking.Notification.Tests.Infrastructure;

public class WebPushVapidSenderTests
{
    private static (string P256dh, string Auth) CreateClientKeys()
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdh.ExportParameters(false);
        var pub = new byte[65];
        pub[0] = 0x04;
        WebPushCrypto.CopyPadded32(p.Q.X!, pub.AsSpan(1, 32));
        WebPushCrypto.CopyPadded32(p.Q.Y!, pub.AsSpan(33, 32));
        return (WebPushCrypto.Base64UrlEncode(pub), WebPushCrypto.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)));
    }

    private static UserPushDevice CreateDevice(string endpoint = "https://fcm.googleapis.com/fcm/send/abc", string? p256dh = null, string? auth = null)
    {
        var keys = CreateClientKeys();
        return UserPushDevice.Create(
            Guid.NewGuid(),
            PushPlatform.WebPush,
            endpoint,
            p256dh ?? keys.P256dh,
            auth ?? keys.Auth,
            "Chrome",
            DateTime.UtcNow);
    }

    private static PushMessage CreateMessage(NotificationPriority priority = NotificationPriority.Normal) =>
        new(Guid.NewGuid(), "Title", "Body", "/bookings/1", "Booking", priority);

    private static PushConfigurationProvider CreateConfig(bool enabled = true) =>
        new(Options.Create(new PushSettings { WebPushEnabled = enabled }), NullLogger<PushConfigurationProvider>.Instance);

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastAuthorization { get; private set; }
        public string? LastTtl { get; private set; }
        public string? LastUrgency { get; private set; }
        public string? LastContentEncoding { get; private set; }
        public byte[]? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastAuthorization = request.Headers.TryGetValues("Authorization", out var auth) ? auth.FirstOrDefault() : null;
            LastTtl = request.Headers.TryGetValues("TTL", out var ttl) ? ttl.FirstOrDefault() : null;
            LastUrgency = request.Headers.TryGetValues("Urgency", out var urgency) ? urgency.FirstOrDefault() : null;
            LastContentEncoding = request.Content?.Headers.ContentEncoding.FirstOrDefault();
            LastBody = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return await handler(request, cancellationToken);
        }
    }

    [Fact]
    public async Task SendAsync_WhenDisabled_ReturnsSkippedWithoutHttpCall()
    {
        var called = false;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
        });
        var sender = new WebPushVapidSender(new HttpClient(handler), CreateConfig(enabled: false), TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        sender.Platform.Should().Be(PushPlatform.WebPush);
        sender.IsConfigured.Should().BeFalse();

        var outcome = await sender.SendAsync(CreateDevice(), CreateMessage());

        outcome.Should().Be(PushDeliveryOutcome.Skipped);
        called.Should().BeFalse();
    }

    [Theory]
    [InlineData("http://insecure.example/sub", "valid", "valid")]
    [InlineData("https://localhost/sub", "valid", "valid")]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", "", "valid")]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", "valid", " ")]
    public async Task SendAsync_WithInvalidEndpointOrKeys_ReturnsInvalidSubscription(string endpoint, string p256dhMode, string authMode)
    {
        var keys = CreateClientKeys();
        var device = UserPushDevice.Create(
            Guid.NewGuid(),
            PushPlatform.WebPush,
            endpoint,
            p256dhMode == "valid" ? keys.P256dh : p256dhMode,
            authMode == "valid" ? keys.Auth : authMode,
            null,
            DateTime.UtcNow);
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)));
        var sender = new WebPushVapidSender(new HttpClient(handler), CreateConfig(), TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        var outcome = await sender.SendAsync(device, CreateMessage());

        outcome.Should().Be(PushDeliveryOutcome.InvalidSubscription);
        handler.LastRequest.Should().BeNull();
    }

    [Theory]
    [InlineData(NotificationPriority.Normal, "normal")]
    [InlineData(NotificationPriority.High, "high")]
    public async Task SendAsync_When201Created_SendsEncryptedPayloadAndVapidHeaders(NotificationPriority priority, string expectedUrgency)
    {
        var config = CreateConfig();
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)));
        var sender = new WebPushVapidSender(new HttpClient(handler), config, TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        var outcome = await sender.SendAsync(CreateDevice(), CreateMessage(priority));

        outcome.Should().Be(PushDeliveryOutcome.Sent);
        handler.LastContentEncoding.Should().Be("aes128gcm");
        handler.LastTtl.Should().Be("3600");
        handler.LastUrgency.Should().Be(expectedUrgency);
        handler.LastAuthorization.Should().StartWith("vapid t=").And.Contain($", k={config.PublicKey}");
        handler.LastBody.Should().NotBeNull();
        handler.LastBody!.Length.Should().BeGreaterThan(86 + 16);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task SendAsync_When404Or410_ReturnsInvalidSubscription(HttpStatusCode statusCode)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)));
        var sender = new WebPushVapidSender(new HttpClient(handler), CreateConfig(), TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        var outcome = await sender.SendAsync(CreateDevice(), CreateMessage());

        outcome.Should().Be(PushDeliveryOutcome.InvalidSubscription);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task SendAsync_WhenUpstreamError_ReturnsTransientFailure(HttpStatusCode statusCode)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)));
        var sender = new WebPushVapidSender(new HttpClient(handler), CreateConfig(), TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        var outcome = await sender.SendAsync(CreateDevice(), CreateMessage());

        outcome.Should().Be(PushDeliveryOutcome.TransientFailure);
    }

    [Fact]
    public async Task SendAsync_WhenHttpClientThrows_ReturnsTransientFailure()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException("network error")));
        var sender = new WebPushVapidSender(new HttpClient(handler), CreateConfig(), TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        var outcome = await sender.SendAsync(CreateDevice(), CreateMessage());

        outcome.Should().Be(PushDeliveryOutcome.TransientFailure);
    }

    [Fact]
    public async Task SendAsync_WhenCallerCancels_PropagatesOperationCanceled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new StubHttpMessageHandler((_, ct) => Task.FromCanceled<HttpResponseMessage>(ct));
        var sender = new WebPushVapidSender(new HttpClient(handler), CreateConfig(), TimeProvider.System, NullLogger<WebPushVapidSender>.Instance);

        var act = () => sender.SendAsync(CreateDevice(), CreateMessage(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
