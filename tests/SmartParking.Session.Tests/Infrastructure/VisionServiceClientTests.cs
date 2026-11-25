using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Infrastructure;
using SmartParking.Session.Infrastructure.ExternalServices.Barrier;
using SmartParking.Session.Infrastructure.ExternalServices.Vision;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>
/// Unit tests for <see cref="VisionServiceClient"/> real confidence parsing, fallback isolation,
/// and <see cref="IBarrierGateway"/> DI mode selection.
/// </summary>
public class VisionServiceClientTests
{
    private static VisionServiceClient CreateClient(HttpMessageHandler handler, VisionServiceOptions? options = null)
    {
        var httpClient = new HttpClient(handler);
        return new VisionServiceClient(
            httpClient,
            Options.Create(options ?? new VisionServiceOptions()),
            NullLogger<VisionServiceClient>.Instance);
    }

    private static HttpMessageHandler StubResponse(HttpStatusCode statusCode, string jsonBody)
    {
        var mock = new Mock<HttpMessageHandler>();
        mock.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() => new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            });
        return mock.Object;
    }

    /// <summary>
    /// Verifies that numeric confidence from Vision API (0..1 ratio) is preserved instead of returning hardcoded 96.5 or 74.0.
    /// </summary>
    [Theory]
    [InlineData(0.934, true, 93.4)]
    [InlineData(0.782, false, 78.2)]
    [InlineData(88.5, false, 88.5)]
    public async Task RecognizePlateAsync_WhenVisionReturnsConfidence_UsesRealConfidence(
        double rawConfidence,
        bool autoAccepted,
        double expectedPercent)
    {
        var json = $$"""
        {
          "success": true,
          "message": "OK",
          "data": {
            "plate": "51K-882.99",
            "confidence": {{rawConfidence.ToString(System.Globalization.CultureInfo.InvariantCulture)}},
            "autoAccepted": {{autoAccepted.ToString().ToLowerInvariant()}},
            "vehicleType": "Car"
          }
        }
        """;
        var client = CreateClient(StubResponse(HttpStatusCode.OK, json));

        var result = await client.RecognizePlateAsync(new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg");

        result.Success.Should().BeTrue();
        result.Plate.Should().Be("51K-882.99");
        result.AutoAccepted.Should().Be(autoAccepted);
        result.ConfidencePercent.Should().Be(expectedPercent);
    }

    /// <summary>
    /// Verifies that when Vision returns an acceptance decision without a numeric confidence field,
    /// ConfidencePercent stays 0 (never fabricated as 96.5 or 74.0) while preserving AutoAccepted.
    /// </summary>
    [Fact]
    public async Task RecognizePlateAsync_WhenVisionOmitsConfidence_DoesNotFabricatePercentage()
    {
        const string json = """
        {
          "success": true,
          "message": "OK",
          "data": {
            "plate": "30A-123.45",
            "autoAccepted": true,
            "vehicleType": "Car"
          }
        }
        """;
        var client = CreateClient(StubResponse(HttpStatusCode.OK, json));

        var result = await client.RecognizePlateAsync(new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg");

        result.Success.Should().BeTrue();
        result.Plate.Should().Be("30A-123.45");
        result.AutoAccepted.Should().BeTrue();
        result.ConfidencePercent.Should().Be(0.0);
    }

    /// <summary>
    /// Verifies that embedded demo metadata inside uploaded bytes is ignored by default when Vision is offline.
    /// </summary>
    [Fact]
    public async Task RecognizePlateAsync_WhenVisionUnreachableAndFallbackDisabled_ReturnsFailureDespiteEmbeddedMetadata()
    {
        var failingHandler = new Mock<HttpMessageHandler>();
        failingHandler.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Vision offline"));

        var client = CreateClient(failingHandler.Object, new VisionServiceOptions
        {
            AllowSimulatedMetadataFallback = false
        });
        var syntheticBytes = Encoding.ASCII.GetBytes("PLATE:51A-12345 SIM_CONF:99");

        var result = await client.RecognizePlateAsync(syntheticBytes, "image/jpeg");

        result.Success.Should().BeFalse();
        result.Plate.Should().BeNull();
        result.AutoAccepted.Should().BeFalse();
        result.ConfidencePercent.Should().Be(0);
        result.ErrorCode.Should().Be("PLATE_NOT_READ");
    }

    /// <summary>
    /// Verifies that embedded demo metadata fallback only activates when explicitly opted in via configuration.
    /// </summary>
    [Fact]
    public async Task RecognizePlateAsync_WhenFallbackExplicitlyEnabled_ReadsEmbeddedMetadata()
    {
        var failingHandler = new Mock<HttpMessageHandler>();
        failingHandler.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Vision offline"));

        var client = CreateClient(failingHandler.Object, new VisionServiceOptions
        {
            AllowSimulatedMetadataFallback = true
        });
        var syntheticBytes = Encoding.ASCII.GetBytes("PLATE:51A-123.45 SIM_CONF:95");

        var result = await client.RecognizePlateAsync(syntheticBytes, "image/jpeg");

        result.Success.Should().BeTrue();
        result.Plate.Should().Be("51A-123.45");
        result.AutoAccepted.Should().BeTrue();
        result.ConfidencePercent.Should().Be(95.0);
    }

    /// <summary>
    /// Verifies that DI resolves SimulatedBarrierGateway by default and ManualBarrierGateway when Barrier:Mode=Manual.
    /// </summary>
    [Theory]
    [InlineData(null, typeof(SimulatedBarrierGateway))]
    [InlineData("Manual", typeof(ManualBarrierGateway))]
    [InlineData("Simulated", typeof(SimulatedBarrierGateway))]
    public void DependencyInjection_SelectsBarrierGatewayFromConfiguration(string? mode, Type expectedType)
    {
        var dict = new Dictionary<string, string?>();
        if (mode != null)
        {
            dict["Barrier:Mode"] = mode;
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSessionInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IBarrierGateway>().Should().BeOfType(expectedType);
    }
}
