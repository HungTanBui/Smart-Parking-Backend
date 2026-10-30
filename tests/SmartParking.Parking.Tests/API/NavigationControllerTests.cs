using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for <see cref="NavigationController"/> using AAA (Arrange-Act-Assert) pattern.
/// </summary>
public class NavigationControllerTests
{
    private readonly Mock<ISender> _senderMock;
    private readonly NavigationController _controller;

    public NavigationControllerTests()
    {
        _senderMock = new Mock<ISender>();
        _controller = new NavigationController(_senderMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [Fact]
    public async Task CalculateEta_WhenValidRequestProvided_ShouldSendQueryAndReturnOkWithTravelEstimate()
    {
        // Arrange
        var request = new CalculateEtaRequestDto
        {
            OriginLatitude = 10.7721,
            OriginLongitude = 106.6982,
            DestinationLatitude = 10.7800,
            DestinationLongitude = 106.7050,
            Mode = "motorcycle"
        };

        var travelEstimate = new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(10.7721, 106.6982),
            DestinationCoordinates = new CoordinatesDto(10.7800, 106.7050),
            TravelMode = "motorcycle",
            Distance = new DistanceDto(1200, "1.2 km"),
            Duration = new DurationDto(240, "4 mins"),
            Status = "OK"
        };

        _senderMock
            .Setup(s => s.Send(It.IsAny<CalculateEtaQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(travelEstimate);

        // Act
        var result = await _controller.CalculateEta(request, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<TravelEstimateDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data.Should().Be(travelEstimate);
        apiResponse.Message.Should().Contain("thành công");

        _senderMock.Verify(s => s.Send(
            It.Is<CalculateEtaQuery>(q =>
                q.OriginLatitude == 10.7721 &&
                q.OriginLongitude == 106.6982 &&
                q.DestinationLatitude == 10.7800 &&
                q.DestinationLongitude == 106.7050 &&
                q.Mode == "motorcycle"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
