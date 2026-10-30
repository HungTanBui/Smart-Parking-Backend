using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for <see cref="ParkingLotsController"/> using AAA (Arrange-Act-Assert) pattern.
/// </summary>
public class ParkingLotsControllerTests
{
    private readonly Mock<ISender> _senderMock;
    private readonly ParkingLotsController _controller;

    public ParkingLotsControllerTests()
    {
        _senderMock = new Mock<ISender>();
        _controller = new ParkingLotsController(_senderMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    private void SetUserContext(string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, role)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);
    }

    [Fact]
    public async Task GetParkingLots_WhenCalledWithDefaultParameters_ShouldSendQueryAndReturnOkWithPagedLots()
    {
        // Arrange
        var pagedResult = new PagedResult<ParkingLotDto>(
            Items: new List<ParkingLotDto>(),
            Page: 1,
            PageSize: 20,
            TotalCount: 0);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetParkingLotsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        // Act
        var result = await _controller.GetParkingLots(
            search: "Quận 1",
            status: "Open",
            includeInactive: false,
            page: 1,
            pageSize: 20,
            userLat: null,
            userLng: null,
            lat: null,
            lng: null,
            radiusMeters: null,
            maxDistance: null,
            minPrice: null,
            maxPrice: null,
            hasAvailableSlots: null,
            onlyAvailable: null,
            hasEvCharging: null,
            sortBy: null,
            sortOrder: null,
            cancellationToken: CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<PagedResult<ParkingLotDto>>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data.Should().BeEquivalentTo(pagedResult);

        _senderMock.Verify(s => s.Send(
            It.Is<GetParkingLotsQuery>(q => q.Search == "Quận 1" && q.Status == "Open" && q.CallerIsAdmin == false),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetParkingLots_WhenCalledWithFallbackAliasesAndAdminUser_ShouldResolveCorrectly()
    {
        // Arrange
        SetUserContext(AuthorizationPolicies.AdminRole);

        var pagedResult = new PagedResult<ParkingLotDto>(new List<ParkingLotDto>(), 1, 10, 0);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetParkingLotsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        // Act
        var result = await _controller.GetParkingLots(
            search: null,
            status: null,
            includeInactive: true,
            page: 1,
            pageSize: 10,
            userLat: null,
            userLng: null,
            lat: 10.77,
            lng: 106.69,
            radiusMeters: null,
            maxDistance: 2500,
            minPrice: 10000,
            maxPrice: 50000,
            hasAvailableSlots: null,
            onlyAvailable: true,
            hasEvCharging: true,
            sortBy: "price",
            sortOrder: "asc",
            cancellationToken: CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        _senderMock.Verify(s => s.Send(
            It.Is<GetParkingLotsQuery>(q =>
                q.UserLatitude == 10.77 &&
                q.UserLongitude == 106.69 &&
                q.RadiusMeters == 2500 &&
                q.HasAvailableSlots == true &&
                q.HasEvCharging == true &&
                q.CallerIsAdmin == true &&
                q.IncludeInactive == true),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetParkingLotById_WhenCalled_ShouldSendQueryWithCorrectIdAndReturnOk()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-01", "Bãi xe trung tâm", "123 Lê Lợi");
        var lotDto = ParkingLotDto.From(lot, null, false);

        _senderMock
            .Setup(s => s.Send(It.Is<GetParkingLotByIdQuery>(q => q.LotId == lot.Id && q.CallerIsAdmin == false), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        // Act
        var result = await _controller.GetParkingLotById(lot.Id, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<ParkingLotDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data.Should().Be(lotDto);

        _senderMock.Verify(s => s.Send(
            It.Is<GetParkingLotByIdQuery>(q => q.LotId == lot.Id && q.CallerIsAdmin == false),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetParkingLotEta_WhenCalled_ShouldSendQueryAndReturnOkWithEtaResponse()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var etaResponse = new ParkingLotEtaResponseDto
        {
            ParkingLotId = lotId,
            ParkingLotName = "Bãi đỗ xe mẫu",
            TravelMode = "driving",
            Distance = new DistanceDto(1500, "1.5 km"),
            Duration = new DurationDto(300, "5 mins"),
            Status = "OK"
        };

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetParkingLotEtaQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(etaResponse);

        // Act
        var result = await _controller.GetParkingLotEta(
            id: lotId,
            originLat: 10.77,
            originLng: 106.69,
            mode: "driving",
            cancellationToken: CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<ParkingLotEtaResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data.Should().Be(etaResponse);

        _senderMock.Verify(s => s.Send(
            It.Is<GetParkingLotEtaQuery>(q => q.ParkingLotId == lotId && q.OriginLatitude == 10.77 && q.OriginLongitude == 106.69 && q.Mode == "driving"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
