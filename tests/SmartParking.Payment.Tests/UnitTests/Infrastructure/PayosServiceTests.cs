using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class PayosServiceTests
{
    [Fact]
    public void PayosService_WhenInstantiatedWithSettings_ShouldConstructSuccessfully()
    {
        // Arrange
        var settings = new PayosSettings
        {
            ClientId = "test_client_id",
            ApiKey = "test_api_key",
            ChecksumKey = "test_checksum_key",
            ReturnUrl = "http://localhost:5173/payment/payos-return",
            CancelUrl = "http://localhost:5173/payment/payos-return?cancel=true"
        };

        // Act
        var service = new PayosService(Options.Create(settings), NullLogger<PayosService>.Instance);

        // Assert
        service.Should().NotBeNull();
    }
}

