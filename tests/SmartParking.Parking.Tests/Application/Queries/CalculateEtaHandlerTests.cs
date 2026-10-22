using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Interfaces.Services;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

namespace SmartParking.Parking.Tests.Application.Queries;

public class CalculateEtaHandlerTests
{
    private readonly Mock<ITravelEstimateService> _travelEstimateServiceMock;
    private readonly CalculateEtaQueryHandler _handler;

    public CalculateEtaHandlerTests()
    {
        _travelEstimateServiceMock = new Mock<ITravelEstimateService>();
        _handler = new CalculateEtaQueryHandler(_travelEstimateServiceMock.Object);
    }

    [Fact]
    public async Task Handle_ShouldCallGoogleMapsService_AndReturnEstimate()
    {
        // Arrange
        var expected = new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(10.7626, 106.6602),
            DestinationCoordinates = new CoordinatesDto(10.7743, 106.7032),
            Distance = new DistanceDto(5400, "5.4 km"),
            Duration = new DurationDto(960, "16 phÃºt"),
            TravelMode = "motorcycle",
            Status = "OK"
        };

        _travelEstimateServiceMock
            .Setup(x => x.GetTravelEstimateAsync(10.7626, 106.6602, 10.7743, 106.7032, "motorcycle", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var query = new CalculateEtaQuery(10.7626, 106.6602, 10.7743, 106.7032, "motorcycle");

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().BeEquivalentTo(expected);
        _travelEstimateServiceMock.Verify(x => x.GetTravelEstimateAsync(10.7626, 106.6602, 10.7743, 106.7032, "motorcycle", It.IsAny<CancellationToken>()), Times.Once);
    }
}
