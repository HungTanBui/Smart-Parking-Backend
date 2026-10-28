using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;
using Xunit;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for <see cref="NavigationController"/>.
/// </summary>
public class NavigationControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly NavigationController _controller;

    /// <summary>
    /// Initializes test dependencies and the controller under test.
    /// </summary>
    public NavigationControllerTests()
    {
        _controller = new NavigationController(_senderMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    /// <summary>
    /// Tests that CalculateEta returns 200 OK with travel estimates on valid input.
    /// </summary>
    [Fact]
    public async Task CalculateEta_ValidRequest_ShouldReturnOkWithEstimate()
    {
        // Arrange
        var request = new CalculateEtaRequestDto
        {
            OriginLatitude = 10.7769,
            OriginLongitude = 106.7009,
            DestinationLatitude = 10.7719,
            DestinationLongitude = 106.6983,
            Mode = "driving"
        };

        var estimateDto = new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(10.7769, 106.7009),
            DestinationCoordinates = new CoordinatesDto(10.7719, 106.6983),
            Distance = new DistanceDto(1500, "1.5 km"),
            Duration = new DurationDto(300, "5 mins"),
            TravelMode = "driving",
            Status = "OK"
        };

        _senderMock
            .Setup(s => s.Send(It.IsAny<CalculateEtaQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(estimateDto);

        // Act
        var result = await _controller.CalculateEta(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = Assert.IsType<ApiResponse<TravelEstimateDto>>(okResult.Value);
        apiResponse.Success.Should().BeTrue();
        apiResponse.Data!.Distance.Meters.Should().Be(1500);
        apiResponse.Data.Duration.Seconds.Should().Be(300);
    }
}
