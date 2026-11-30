using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Tests.Application;

public class PushDevicesTests
{
    private readonly FakeNotificationRepository _repo = new();
    private readonly Guid _alice = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();
    private readonly Mock<IPushConfigProvider> _configProvider = new();

    public PushDevicesTests()
    {
        _configProvider.Setup(c => c.GetConfig()).Returns(new PushConfigDto(true, "BEl62iUYgUivxIkv69yViEuiBIa-Ib9-SkvMeAtA3LFgDzkrxZJjSgSnfckjBJuBkr3qBUYIHBQFLXYp5Nksh8"));
    }

    private PushDeviceHandlers Handlers() => new(_repo, _repo, _configProvider.Object, TimeProvider.System);

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/sub", true)]
    [InlineData("https://8.8.8.8/push", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://user:pass@fcm.googleapis.com/sub", false)]
    [InlineData("not-a-url", false)]
    [InlineData("https://localhost/sub", false)]
    [InlineData("https://sub.localhost/sub", false)]
    [InlineData("https://printer.local/sub", false)]
    [InlineData("https://127.0.0.1/sub", false)]
    [InlineData("https://10.0.0.5/sub", false)]
    [InlineData("https://172.16.0.1/sub", false)]
    [InlineData("https://172.31.255.254/sub", false)]
    [InlineData("https://192.168.1.10/sub", false)]
    [InlineData("https://169.254.169.254/latest/meta-data", false)]
    [InlineData("https://100.64.0.1/sub", false)]
    [InlineData("https://0.0.0.0/sub", false)]
    [InlineData("https://224.0.0.1/sub", false)]
    [InlineData("https://[::1]/sub", false)]
    [InlineData("https://[::]/sub", false)]
    [InlineData("https://[fe80::1]/sub", false)]
    [InlineData("https://[fc00::1]/sub", false)]
    [InlineData("https://[ff02::1]/sub", false)]
    [InlineData("https://[::ffff:127.0.0.1]/sub", false)]
    [InlineData("https://[::ffff:10.0.0.1]/sub", false)]
    public void IsValidWebPushEndpoint_EnforcesHttpsAndSsrfChecks(string? endpoint, bool expected)
    {
        PushEndpointValidator.IsValidWebPushEndpoint(endpoint).Should().Be(expected);
    }

    [Fact]
    public void IsValidWebPushEndpoint_OverMaxLength_ReturnsFalse()
    {
        var longEndpoint = "https://push.example.com/" + new string('a', PushEndpointValidator.MaxEndpointLength);
        PushEndpointValidator.IsValidWebPushEndpoint(longEndpoint).Should().BeFalse();
    }

    [Fact]
    public void IsBlockedIpAddress_AllowsPublicIpv4AndIpv6()
    {
        PushEndpointValidator.IsBlockedIpAddress(IPAddress.Parse("8.8.8.8")).Should().BeFalse();
        PushEndpointValidator.IsBlockedIpAddress(IPAddress.Parse("2001:4860:4860::8888")).Should().BeFalse();
    }

    [Theory]
    [InlineData("dGVzdC1rZXk", true)]
    [InlineData("dGVzdC1rZXk=", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("abc+def", false)]
    [InlineData("abc/def", false)]
    [InlineData("abc def", false)]
    [InlineData("a", false)]
    [InlineData("!!!!", false)]
    public void IsValidBase64Url_ValidatesEncoding(string? value, bool expected)
    {
        PushEndpointValidator.IsValidBase64Url(value).Should().Be(expected);
    }

    [Fact]
    public void IsValidBase64Url_Over512_ReturnsFalse()
    {
        PushEndpointValidator.IsValidBase64Url(new string('a', 513)).Should().BeFalse();
    }

    [Fact]
    public void RegisterAndUnregisterValidators_ValidateWebPushAndFcm()
    {
        var validator = new RegisterPushDeviceCommandValidator();

        validator.Validate(new RegisterPushDeviceCommand(
            _alice, "WebPush", "https://fcm.googleapis.com/fcm/send/1", "dGVzdC1rZXk", "dGVzdC1hdXRo", "Chrome")).IsValid.Should().BeTrue();
        validator.Validate(new RegisterPushDeviceCommand(
            _alice, "Fcm", "fcm-token-123", null, null, "Android")).IsValid.Should().BeTrue();

        validator.Validate(new RegisterPushDeviceCommand(
            _alice, null!, "123", null, null, null)).IsValid.Should().BeFalse();
        validator.Validate(new RegisterPushDeviceCommand(
            _alice, "Sms", "123", null, null, null)).IsValid.Should().BeFalse();
        validator.Validate(new RegisterPushDeviceCommand(
            _alice, "WebPush", "http://bad.example/sub", "bad+", "bad/", null)).IsValid.Should().BeFalse();
        validator.Validate(new RegisterPushDeviceCommand(
            _alice, "Fcm", "", null, null, null)).IsValid.Should().BeFalse();
        validator.Validate(new RegisterPushDeviceCommand(
            _alice, "Fcm", new string('x', PushEndpointValidator.MaxFcmTokenLength + 1), null, null, null)).IsValid.Should().BeFalse();

        var unreg = new UnregisterPushDeviceCommandValidator();
        unreg.Validate(new UnregisterPushDeviceCommand(_alice, "https://fcm.googleapis.com/fcm/send/1")).IsValid.Should().BeTrue();
        unreg.Validate(new UnregisterPushDeviceCommand(_alice, "")).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task RegisterListDeleteUnregister_Lifecycle_EnforcesUpsertAndOwnership()
    {
        var h = Handlers();
        var config = await h.Handle(new GetPushConfigQuery(), CancellationToken.None);
        config.WebPushEnabled.Should().BeTrue();

        var endpoint = "https://fcm.googleapis.com/fcm/send/device-1";
        var created = await h.Handle(new RegisterPushDeviceCommand(_alice, "WebPush", endpoint, "dGVzdC1rZXk", "dGVzdC1hdXRo", "Edge"), CancellationToken.None);
        created.IsActive.Should().BeTrue();
        created.DeviceName.Should().Be("Edge");

        // Upsert refreshes same (UserId, TokenHash) instead of inserting duplicate
        var refreshed = await h.Handle(new RegisterPushDeviceCommand(_alice, "WebPush", endpoint, "bmV3LWtleQ", "bmV3LWF1dGg", "Edge v2"), CancellationToken.None);
        refreshed.Id.Should().Be(created.Id);
        refreshed.DeviceName.Should().Be("Edge v2");
        _repo.PushDevices.Should().ContainSingle();

        // Bob has his own device
        var bobs = await h.Handle(new RegisterPushDeviceCommand(_bob, "Fcm", "bob-fcm-token", null, null, "Pixel"), CancellationToken.None);

        var aliceList = await h.Handle(new GetPushDevicesQuery(_alice), CancellationToken.None);
        aliceList.Should().ContainSingle().Which.Id.Should().Be(created.Id);

        // IDOR check: Alice cannot delete Bob's device
        var actIdor = () => h.Handle(new DeletePushDeviceCommand(_alice, bobs.Id), CancellationToken.None);
        await actIdor.Should().ThrowAsync<NotFoundException>();

        // Alice deletes her own device
        await h.Handle(new DeletePushDeviceCommand(_alice, created.Id), CancellationToken.None);
        (await h.Handle(new GetPushDevicesQuery(_alice), CancellationToken.None)).Should().BeEmpty();

        // Unregister on already inactive or missing device is a safe no-op
        await h.Handle(new UnregisterPushDeviceCommand(_alice, endpoint), CancellationToken.None);
        await h.Handle(new UnregisterPushDeviceCommand(_alice, "https://fcm.googleapis.com/fcm/send/missing"), CancellationToken.None);

        // Re-register reactivates; then Unregister deactivates
        await h.Handle(new RegisterPushDeviceCommand(_alice, "WebPush", endpoint, "dGVzdC1rZXk", "dGVzdC1hdXRo", "Edge"), CancellationToken.None);
        (await h.Handle(new GetPushDevicesQuery(_alice), CancellationToken.None)).Should().ContainSingle();
        await h.Handle(new UnregisterPushDeviceCommand(_alice, endpoint), CancellationToken.None);
        (await h.Handle(new GetPushDevicesQuery(_alice), CancellationToken.None)).Should().BeEmpty();
    }
}
