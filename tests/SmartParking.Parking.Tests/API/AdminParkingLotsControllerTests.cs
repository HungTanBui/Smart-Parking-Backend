using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.DTOs;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.AssignLotManager;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.SetParkingLotActive;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using Xunit;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for <see cref="AdminParkingLotsController"/>.
/// </summary>
public class AdminParkingLotsControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly AdminParkingLotsController _controller;
    private readonly Guid _adminUserId = Guid.NewGuid();

    /// <summary>
    /// Initializes test dependencies and admin user context.
    /// </summary>
    public AdminParkingLotsControllerTests()
    {
        _controller = new AdminParkingLotsController(_senderMock.Object);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, _adminUserId.ToString()),
            new(ClaimTypes.Role, "Admin")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    /// <summary>
    /// Helper method to create a test ParkingLotDto instance.
    /// </summary>
    private static ParkingLotDto CreateTestLotDto(Guid id, string code = "LOT-01", string name = "Central Lot", bool isActive = true)
    {
        return new ParkingLotDto(
            Id: id,
            Code: code,
            Name: name,
            Address: "123 Main St",
            Description: "Downtown Lot",
            Latitude: 10.7769m,
            Longitude: 106.7009m,
            EntranceLatitude: null,
            EntranceLongitude: null,
            Status: "Open",
            StatusReason: null,
            IsActive: isActive,
            Is24Hours: true,
            OpenTime: null,
            CloseTime: null,
            ContactPhone: "0901234567",
            HeightLimitMeters: null,
            IsCovered: true,
            Amenities: Array.Empty<string>(),
            SearchRadiusMeters: 500,
            SupportedVehicleTypes: new[] { "Car" },
            TotalFloors: 1,
            TotalCapacity: 50,
            Slots: new LotSlotStatsDto(50, 20, 0, 30, 0, 0, 60.0),
            CreatedAt: DateTime.UtcNow,
            CreatedBy: null,
            UpdatedAt: null,
            UpdatedBy: null,
            ManagerId: Guid.NewGuid());
    }

    /// <summary>
    /// Tests that GetParkingLots returns 200 OK with paged lot results.
    /// </summary>
    [Fact]
    public async Task GetParkingLots_ShouldReturnOkWithPagedResults()
    {
        // Arrange
        var lotDto = CreateTestLotDto(Guid.NewGuid());
        var pagedResult = new PagedResult<ParkingLotDto>(new List<ParkingLotDto> { lotDto }, 1, 1, 20);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetParkingLotsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        // Act
        var result = await _controller.GetParkingLots(null, null, true, 1, 20, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var apiResponse = Assert.IsType<ApiResponse<PagedResult<ParkingLotDto>>>(okResult.Value);
        apiResponse.Data!.Items.Should().HaveCount(1);
    }

    /// <summary>
    /// Tests that CreateParkingLot returns 201 Created with the created lot data.
    /// </summary>
    [Fact]
    public async Task CreateParkingLot_ShouldReturnCreatedResult()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId);

        _senderMock
            .Setup(s => s.Send(It.IsAny<CreateParkingLotCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        var request = new CreateParkingLotRequest
        {
            Code = "LOT-01",
            Name = "Central Lot",
            Address = "123 Main St",
            Latitude = 10.7769m,
            Longitude = 106.7009m
        };

        // Act
        var result = await _controller.CreateParkingLot(request, CancellationToken.None);

        // Assert
        var createdResult = Assert.IsType<CreatedResult>(result);
        createdResult.StatusCode.Should().Be(StatusCodes.Status201Created);
        createdResult.Location.Should().Be($"/api/v1/parking-lots/{lotId}");
    }

    /// <summary>
    /// Tests that AssignManager returns 200 OK with updated manager information.
    /// </summary>
    [Fact]
    public async Task AssignManager_ShouldReturnOkResult()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId);

        _senderMock
            .Setup(s => s.Send(It.IsAny<AssignLotManagerCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        var request = new AssignLotManagerRequest { ManagerId = managerId };

        // Act
        var result = await _controller.AssignManager(lotId, request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that Deactivate deactivates the lot and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task Deactivate_ShouldReturnOkResult()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId, isActive: false);

        _senderMock
            .Setup(s => s.Send(It.IsAny<SetParkingLotActiveCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        // Act
        var result = await _controller.Deactivate(lotId, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that Activate reactivates the lot and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task Activate_ShouldReturnOkResult()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId, isActive: true);

        _senderMock
            .Setup(s => s.Send(It.IsAny<SetParkingLotActiveCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        // Act
        var result = await _controller.Activate(lotId, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
    }
}
