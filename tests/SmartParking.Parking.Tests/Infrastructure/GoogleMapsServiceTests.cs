using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using SmartParking.Parking.Infrastructure.ExternalServices.GoogleMaps;

namespace SmartParking.Parking.Tests.Infrastructure;

public class GoogleMapsServiceTests
{
    private readonly IMemoryCache _memoryCache;
    private readonly Mock<ILogger<GoogleMapsService>> _loggerMock;

    public GoogleMapsServiceTests()
    {
        _memoryCache = new MemoryCache(new MemoryCacheOptions());
        _loggerMock = new Mock<ILogger<GoogleMapsService>>();
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenSameCoordinates_ShouldReturnZeroImmediately()
    {
        // Arrange
        var options = Options.Create(new GoogleMapsOptions { ApiKey = "fake-key" });
        var httpClient = new HttpClient();
        var service = new GoogleMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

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
        var options = Options.Create(new GoogleMapsOptions { ApiKey = "" });
        var httpClient = new HttpClient();
        var service = new GoogleMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act - Đi từ Q5 (10.755) đến Nguyễn Huệ Q1 (10.774)
        var result = await service.GetTravelEstimateAsync(10.7550, 106.6650, 10.7743, 106.7032, "driving");

        // Assert
        result.Should().NotBeNull();
        result.Distance.Meters.Should().BeGreaterThan(0);
        result.Duration.Seconds.Should().BeGreaterThan(0);
        result.IsFallback.Should().BeTrue();
        result.Status.Should().Be("FALLBACK_ESTIMATE");
        result.Distance.Text.Should().Contain("km");
        result.Duration.Text.Should().Contain("phút");
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenGoogleApiReturnsOk_ShouldParseCorrectly()
    {
        // Arrange
        var googleJsonResponse = """
        {
           "destination_addresses" : [ "68A Đường Nguyễn Huệ, Bến Nghé, Quận 1, Hồ Chí Minh, Việt Nam" ],
           "origin_addresses" : [ "123 An Dương Vương, Phường 8, Quận 5, Hồ Chí Minh, Việt Nam" ],
           "rows" : [
              {
                 "elements" : [
                    {
                       "distance" : {
                          "text" : "5,4 km",
                          "value" : 5420
                       },
                       "duration" : {
                          "text" : "16 phút",
                          "value" : 960
                       },
                       "status" : "OK"
                    }
                 ]
              }
           ],
           "status" : "OK"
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
                Content = new StringContent(googleJsonResponse)
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var options = Options.Create(new GoogleMapsOptions
        {
            ApiKey = "valid-api-key",
            BaseUrl = "https://maps.googleapis.com/maps/api/distancematrix/json"
        });

        var service = new GoogleMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act
        var result = await service.GetTravelEstimateAsync(10.7550, 106.6650, 10.7743, 106.7032, "driving");

        // Assert
        result.Should().NotBeNull();
        result.Distance.Meters.Should().Be(5420);
        result.Distance.Text.Should().Be("5,4 km");
        result.Duration.Seconds.Should().Be(960);
        result.Duration.Text.Should().Be("16 phút");
        result.OriginAddress.Should().Contain("An Dương Vương");
        result.DestinationAddress.Should().Contain("Nguyễn Huệ");
        result.IsFallback.Should().BeFalse();
        result.Status.Should().Be("OK");
    }

    [Fact]
    public async Task GetTravelEstimateAsync_WhenGoogleApiReturnsError_ShouldFallbackToHaversine()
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
        var options = Options.Create(new GoogleMapsOptions
        {
            ApiKey = "any-key",
            EnableFallback = true
        });

        var service = new GoogleMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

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
                Content = new StringContent("""{"status":"OK","rows":[{"elements":[{"status":"OK","distance":{"value":3000,"text":"3 km"},"duration":{"value":600,"text":"10 phút"}}]}]}""")
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var options = Options.Create(new GoogleMapsOptions { ApiKey = "valid-key" });
        var service = new GoogleMapsService(httpClient, options, _memoryCache, _loggerMock.Object);

        // Act - Call twice with slightly different coordinates (in same 110m bucket ~ 3 decimal places)
        var result1 = await service.GetTravelEstimateAsync(10.75512, 106.66512, 10.7743, 106.7032, "driving");
        var result2 = await service.GetTravelEstimateAsync(10.75519, 106.66519, 10.7743, 106.7032, "driving");

        // Assert
        result1.Distance.Meters.Should().Be(3000);
        result2.Distance.Meters.Should().Be(3000);

        // HTTP handler should only be called once because the second call hits memory cache
        handlerMock.Protected().Verify(
            "SendAsync",
            Times.Once(),
            ItExpr.IsAny<HttpRequestMessage>(),
            ItExpr.IsAny<CancellationToken>());
    }

    [Theory]
    [InlineData("walking")]
    [InlineData("bicycling")]
    [InlineData("driving")]
    [InlineData("motorcycle")]
    public void CalculateHaversineEstimate_DifferentTravelModes_ShouldReflectDifferentDurations(string mode)
    {
        // Act - ~5km straight distance
        var estimate = GoogleMapsService.CalculateHaversineEstimate(10.7550, 106.6650, 10.7743, 106.7032, mode);

        // Assert
        estimate.Distance.Meters.Should().BeGreaterThan(0);
        estimate.Duration.Seconds.Should().BeGreaterThan(0);
        estimate.IsFallback.Should().BeTrue();

        // Walking duration should be longer than bicycling, which is longer than driving
        if (mode == "walking")
        {
            var drivingEstimate = GoogleMapsService.CalculateHaversineEstimate(10.7550, 106.6650, 10.7743, 106.7032, "driving");
            estimate.Duration.Seconds.Should().BeGreaterThan(drivingEstimate.Duration.Seconds);
        }
    }
}
