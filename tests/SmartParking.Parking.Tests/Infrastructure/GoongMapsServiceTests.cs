using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using SmartParking.Parking.Infrastructure.ExternalServices.GoongMaps;

namespace SmartParking.Parking.Tests.Infrastructure;

public class GoongMapsServiceTests
{
    private readonly IMemoryCache _memoryCache;
    private readonly Mock<ILogger<GoongMapsService>> _loggerMock;

    public GoongMapsServiceTests()
    {
        _memoryCache = new MemoryCache(new MemoryCacheOptions());
        _loggerMock = new Mock<ILogger<GoongMapsService>>();
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenSameCoordinates_ShouldReturnZeroImmediately()
    {
        // Arrange
        var options = Options.Create(new GoongMapsOptions { ApiKey = "fake-key" });
        var httpClient = new HttpClient();
        var service = new GoongMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act
        var result = await service.GetTravelEstimateAsync(10.7743, 106.7032, 10.7743, 106.7032, "driving");

        // Assert
        result.Should().NotBeNull();
        result.Distance.Meters.Should().Be(0);
        result.Duration.Seconds.Should().Be(0);
        result.Status.Should().Be("OK");
        result.IsFallback.Should().BeFalse();
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenApiKeyIsEmpty_ShouldUseHaversineFallback()
    {
        // Arrange
        var options = Options.Create(new GoongMapsOptions { ApiKey = "" });
        var httpClient = new HttpClient();
        var service = new GoongMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act
        var result = await service.GetTravelEstimateAsync(10.7550, 106.6650, 10.7743, 106.7032, "driving");

        // Assert
        result.Should().NotBeNull();
        result.Distance.Meters.Should().BeGreaterThan(0);
        result.Duration.Seconds.Should().BeGreaterThan(0);
        result.IsFallback.Should().BeTrue();
        result.Status.Should().Be("FALLBACK_ESTIMATE");
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenGoongApiReturnsOk_ShouldParseCorrectly()
    {
        // Arrange
        var goongJsonResponse = """
        {
           "rows" : [
              {
                 "elements" : [
                    {
                       "distance" : {
                          "text" : "3.07 km",
                          "value" : 3067
                       },
                       "duration" : {
                          "text" : "12 phút",
                          "value" : 707
                       },
                       "status" : "OK"
                    }
                 ]
              }
           ]
        }
        """;

        var handlerMock = new Mock<HttpMessageHandler>();
        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
                Content = new StringContent(goongJsonResponse)
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var options = Options.Create(new GoongMapsOptions
        {
            ApiKey = "valid-goong-key",
            BaseUrl = "https://rsapi.goong.io/DistanceMatrix"
        });

        var service = new GoongMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act
        var result = await service.GetTravelEstimateAsync(21.0285, 105.8544, 21.0368, 105.8346, "driving");

        // Assert
        result.Should().NotBeNull();
        result.Distance.Meters.Should().Be(3067);
        result.Distance.Text.Should().Be("3.07 km");
        result.Duration.Seconds.Should().Be(707);
        result.Duration.Text.Should().Be("12 phút");
        result.IsFallback.Should().BeFalse();
        result.Status.Should().Be("OK");
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenApiFailsAndFallbackEnabled_ShouldFallbackToHaversine()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();
        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.InternalServerError
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var options = Options.Create(new GoongMapsOptions
        {
            ApiKey = "valid-goong-key",
            EnableFallback = true
        });

        var service = new GoongMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act
        var result = await service.GetTravelEstimateAsync(10.7550, 106.6650, 10.7743, 106.7032, "driving");

        // Assert
        result.Should().NotBeNull();
        result.IsFallback.Should().BeTrue();
        result.Distance.Meters.Should().BeGreaterThan(0);
        result.Status.Should().Be("FALLBACK_ESTIMATE");
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenCalledRepeatedly_ShouldHitMemoryCache()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();
        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
                Content = new StringContent("""{"rows":[{"elements":[{"status":"OK","distance":{"value":3067,"text":"3.07 km"},"duration":{"value":707,"text":"12 phút"}}]}]}""")
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var options = Options.Create(new GoongMapsOptions { ApiKey = "valid-goong-key" });
        var service = new GoongMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act
        var result1 = await service.GetTravelEstimateAsync(21.02851, 105.85441, 21.03688, 105.83461, "driving");
        var result2 = await service.GetTravelEstimateAsync(21.02852, 105.85442, 21.03688, 105.83461, "driving");

        // Assert
        result1.Distance.Meters.Should().Be(3067);
        result2.Distance.Meters.Should().Be(3067);

        handlerMock.Protected().Verify(
            "SendAsync",
            Times.Once(),
            ItExpr.IsAny<HttpRequestMessage>(),
            ItExpr.IsAny<CancellationToken>());
    }
}
