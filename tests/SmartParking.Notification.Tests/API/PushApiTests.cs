using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SmartParking.Notification.API.Grpc;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Notification.Tests.API;

public class PushApiTests : IClassFixture<AuthenticatedNotificationApiFactory>
{
    private readonly AuthenticatedNotificationApiFactory _factory;
    private readonly HttpClient _client;
    private readonly Guid _userId = Guid.NewGuid();

    public PushApiTests(AuthenticatedNotificationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken(_userId));
    }

    [Theory]
    [InlineData("/api/v1/notifications/push-config")]
    [InlineData("/api/v1/notifications/devices")]
    public async Task PushGetEndpoints_WithoutToken_ShouldReturn401(string path)
    {
        using var anon = _factory.CreateClient();
        var response = await anon.GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetPushConfig_ShouldReturn200WithVapidKey()
    {
        var response = await _client.GetAsync("/api/v1/notifications/push-config");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("webPushEnabled").GetBoolean().Should().BeTrue();
        data.GetProperty("vapidPublicKey").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Preferences_WithPushEnabledNull_PreservesExistingPushSetting()
    {
        var disablePush = await _client.PutAsJsonAsync("/api/v1/notifications/preferences", new { emailEnabled = true, pushEnabled = false });
        disablePush.StatusCode.Should().Be(HttpStatusCode.OK);

        // Omitting pushEnabled sends null, which must preserve PushEnabled = false
        var toggleEmail = await _client.PutAsJsonAsync("/api/v1/notifications/preferences", new { emailEnabled = false });
        toggleEmail.StatusCode.Should().Be(HttpStatusCode.OK);

        var pref = _factory.Repository.Preferences.Single(p => p.UserId == _userId);
        pref.EmailEnabled.Should().BeFalse();
        pref.PushEnabled.Should().BeFalse();

        // Explicitly re-enabling pushEnabled on an existing row updates PushEnabled to true
        var enablePush = await _client.PutAsJsonAsync("/api/v1/notifications/preferences", new { emailEnabled = true, pushEnabled = true });
        enablePush.StatusCode.Should().Be(HttpStatusCode.OK);
        pref.EmailEnabled.Should().BeTrue();
        pref.PushEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Devices_RegisterListDeleteAndUnregister_WorksEndToEnd()
    {
        var endpoint = $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid()}";
        var register = await _client.PostAsJsonAsync("/api/v1/notifications/devices", new
        {
            platform = "WebPush",
            endpointOrToken = endpoint,
            p256dh = "dGVzdC1rZXk",
            auth = "dGVzdC1hdXRo",
            deviceName = "Chrome Test"
        });
        register.StatusCode.Should().Be(HttpStatusCode.OK, await register.Content.ReadAsStringAsync());

        using var regJson = JsonDocument.Parse(await register.Content.ReadAsStringAsync());
        var deviceId = regJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        var list = await _client.GetAsync("/api/v1/notifications/devices");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await list.Content.ReadAsStringAsync()).Should().Contain(deviceId.ToString());

        // Foreign device delete returns 404 (IDOR protection)
        var otherDevice = UserPushDevice.Create(Guid.NewGuid(), PushPlatform.Fcm, "other-token", null, null, null, DateTime.UtcNow);
        _factory.Repository.PushDevices.Add(otherDevice);
        var foreignDelete = await _client.DeleteAsync($"/api/v1/notifications/devices/{otherDevice.Id}");
        foreignDelete.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Owner delete returns 200 and removes from active list
        var ownDelete = await _client.DeleteAsync($"/api/v1/notifications/devices/{deviceId}");
        ownDelete.StatusCode.Should().Be(HttpStatusCode.OK);

        // Re-register then unregister by endpoint
        await _client.PostAsJsonAsync("/api/v1/notifications/devices", new
        {
            platform = "WebPush",
            endpointOrToken = endpoint,
            p256dh = "dGVzdC1rZXk",
            auth = "dGVzdC1hdXRo",
            deviceName = "Chrome Test"
        });
        var unreg = await _client.PostAsJsonAsync("/api/v1/notifications/devices/unregister", new { endpointOrToken = endpoint });
        unreg.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.Repository.PushDevices.Single(d => d.Id == deviceId).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task RegisterDevice_WithSsrfEndpoint_ShouldReturn400Envelope()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/notifications/devices", new
        {
            platform = "WebPush",
            endpointOrToken = "https://127.0.0.1/evil",
            p256dh = "dGVzdC1rZXk",
            auth = "dGVzdC1hdXRo"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errorCode").GetString().Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public async Task GrpcSend_ForwardsSendPushAndPriority()
    {
        var senderMock = new Mock<ISender>();
        var service = new NotificationGrpcService(senderMock.Object, new ConfigurationBuilder().Build());
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.LocalPort = NotificationGrpcService.DefaultGrpcPort;

        SendNotificationCommand? captured = null;
        senderMock.Setup(s => s.Send(It.IsAny<SendNotificationCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SendNotificationResult>, CancellationToken>((cmd, _) => captured = (SendNotificationCommand)cmd)
            .ReturnsAsync(new SendNotificationResult(Guid.NewGuid(), true));

        await service.Send(new SendNotificationRequest
        {
            UserId = Guid.NewGuid().ToString(),
            Category = "Booking",
            Title = "Title",
            Body = "Body",
            DedupKey = "k",
            SendPush = true,
            Priority = "High"
        }, new TestCallContext(httpContext));

        captured.Should().NotBeNull();
        captured!.SendPush.Should().BeTrue();
        captured.Priority.Should().Be("High");
    }

    private sealed class TestCallContext(HttpContext httpContext) : ServerCallContext
    {
        protected override string MethodCore => "Send";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => null!;
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
        protected override IDictionary<object, object> UserStateCore => new Dictionary<object, object> { ["__HttpContext"] = httpContext };
    }
}
