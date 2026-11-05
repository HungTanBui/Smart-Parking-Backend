using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class WalletQrServiceTests
{
    private readonly WalletQrService _service;

    public WalletQrServiceTests()
    {
        var configuration = new ConfigurationBuilder().Build();
        _service = new WalletQrService(configuration, NullLogger<WalletQrService>.Instance);
    }

    [Fact]
    public void GenerateStaticQrPayload_ShouldReturnSignedPayload()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var walletId = Guid.NewGuid();

        // Act
        var payload = _service.GenerateStaticQrPayload(userId, walletId);

        // Assert
        payload.Should().StartWith($"SPACEIN:WALLET:{userId}:{walletId}:");
    }

    [Fact]
    public void DecodeStaticQr_WithValidSignedPayload_ShouldReturnSuccess()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var walletId = Guid.NewGuid();
        var payload = _service.GenerateStaticQrPayload(userId, walletId);

        // Act
        var result = _service.DecodeStaticQr(payload);

        // Assert
        result.IsValid.Should().BeTrue();
        result.UserId.Should().Be(userId);
        result.WalletId.Should().Be(walletId);
        result.Error.Should().BeNull();
    }

    [Fact]
    public void DecodeStaticQr_WithTamperedPayload_ShouldReturnInvalid()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var walletId = Guid.NewGuid();
        var payload = _service.GenerateStaticQrPayload(userId, walletId);
        var tamperedPayload = payload.Replace(userId.ToString(), Guid.NewGuid().ToString());

        // Act
        var result = _service.DecodeStaticQr(tamperedPayload);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Error.Should().Contain("thay đổi");
    }

    [Fact]
    public void DecodeStaticQr_WithLegacyFrontendFormat_ShouldReturnSuccess()
    {
        // Arrange
        var walletId = Guid.NewGuid();
        var legacyQr = $"SPACEIN-WALLET:{walletId}:9988776655443322";

        // Act
        var result = _service.DecodeStaticQr(legacyQr);

        // Assert
        result.IsValid.Should().BeTrue();
        result.WalletId.Should().Be(walletId);
    }

    [Fact]
    public void BuildQrImageUrl_ShouldReturnValidUrl()
    {
        // Act
        var url = _service.BuildQrImageUrl("SPACEIN:TEST", 300);

        // Assert
        url.Should().Contain("api.qrserver.com");
        url.Should().Contain("300x300");
    }
}

