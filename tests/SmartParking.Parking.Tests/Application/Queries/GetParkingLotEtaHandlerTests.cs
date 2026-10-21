using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.Application.Common.Interfaces.Services;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetParkingLotEtaHandlerTests
{
    private readonly Mock<IParkingLotRepository> _lotRepositoryMock;
    private readonly Mock<ITravelEstimateService> _travelEstimateServiceMock;
    private readonly Mock<ILogger<GetParkingLotEtaQueryHandler>> _loggerMock;
    private readonly GetParkingLotEtaQueryHandler _handler;

    public GetParkingLotEtaHandlerTests()
    {
        _lotRepositoryMock = new Mock<IParkingLotRepository>();
        _travelEstimateServiceMock = new Mock<ITravelEstimateService>();
        _loggerMock = new Mock<ILogger<GetParkingLotEtaQueryHandler>>();

        _handler = new GetParkingLotEtaQueryHandler(
            _lotRepositoryMock.Object,
            _travelEstimateServiceMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_WhenLotNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        _lotRepositoryMock
            .Setup(x => x.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var query = new GetParkingLotEtaQuery(lotId, 10.7626, 106.6602, "driving");

        // Act
        Func<Task> act = async () => await _handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .Where(e => e.ErrorCode == "NOT_FOUND" && e.ErrorField == "ParkingLotId");
    }

    [Fact]
    public async Task Handle_WhenLotFound_ShouldReturnCorrectEtaDto()
    {
        // Arrange
        var lot = ParkingLot.Create(
            code: "bai-xe-test",
            name: "Bãi Xe Trung Tâm",
            address: "123 Lê Lợi, Q1, TP.HCM",
            totalFloors: 3,
            latitude: 10.7750,
            longitude: 106.7000);

        _lotRepositoryMock
            .Setup(x => x.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        var expectedEstimate = new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(10.7626, 106.6602),
            DestinationCoordinates = new CoordinatesDto(10.7750, 106.7000),
            OriginAddress = "10.7626, 106.6602",
            DestinationAddress = "123 Lê Lợi, Q1, TP.HCM",
            Distance = new DistanceDto(4500, "4.5 km"),
            Duration = new DurationDto(720, "12 phút"),
            TravelMode = "driving",
            Status = "OK",
            IsFallback = false,
            CalculatedAt = DateTime.UtcNow
        };

        _travelEstimateServiceMock
            .Setup(x => x.GetTravelEstimateAsync(10.7626, 106.6602, 10.7750, 106.7000, "driving", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedEstimate);

        var query = new GetParkingLotEtaQuery(lot.Id, 10.7626, 106.6602, "driving");

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.ParkingLotId.Should().Be(lot.Id);
        result.ParkingLotName.Should().Be("Bãi Xe Trung Tâm");
        result.Distance.Meters.Should().Be(4500);
        result.Distance.Text.Should().Be("4.5 km");
        result.Duration.Seconds.Should().Be(720);
        result.Duration.Text.Should().Be("12 phút");
        result.IsFallback.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WhenLotHasNullCoordinates_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var lot = ParkingLot.Create(
            code: "bai-xe-no-coords",
            name: "Bãi Xe Chưa Có Toạ Độ",
            address: "Nguyễn Huệ, Q1",
            totalFloors: 2); // latitude and longitude default to null

        _lotRepositoryMock
            .Setup(x => x.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        var query = new GetParkingLotEtaQuery(lot.Id, 10.7626, 106.6602, null);

        // Act
        Func<Task> act = async () => await _handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BusinessRuleException>()
            .Where(e => e.ErrorCode == "PARKING_LOT_COORDINATES_MISSING" && e.ErrorField == "ParkingLotId");

        // Không được gọi provider bản đồ với tọa độ đoán mò
        _travelEstimateServiceMock.Verify(
            x => x.GetTravelEstimateAsync(It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
