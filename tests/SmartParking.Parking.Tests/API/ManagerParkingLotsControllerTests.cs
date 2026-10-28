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
using SmartParking.Parking.Application.Features.Dashboard;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.UpdateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using Xunit;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for <see cref="ManagerParkingLotsController"/>.
/// </summary>
public class ManagerParkingLotsControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly ManagerParkingLotsController _controller;
    private readonly Guid _managerUserId = Guid.NewGuid();

    /// <summary>
    /// Initializes test dependencies and manager user context.
    /// </summary>
    public ManagerParkingLotsControllerTests()
    {
        _controller = new ManagerParkingLotsController(_senderMock.Object);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, _managerUserId.ToString()),
            new(ClaimTypes.Role, "Manager")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity),
                Request = { Path = "/api/v1/manager/parking-lots" }
            }
        };
    }

    /// <summary>
    /// Helper method to create a test ParkingLotDto instance.
    /// </summary>
    private static ParkingLotDto CreateTestLotDto(Guid id, string code = "LOT-01", string name = "My Lot")
    {
        return new ParkingLotDto(
            Id: id,
            Code: code,
            Name: name,
            Address: "123 Main St",
            Description: "Manager Lot",
            Latitude: 10.7769m,
            Longitude: 106.7009m,
            EntranceLatitude: null,
            EntranceLongitude: null,
            Status: "Open",
            StatusReason: null,
            IsActive: true,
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
            UpdatedBy: null);
    }

    /// <summary>
    /// Tests that GetMyLots returns 200 OK with lots assigned to the calling manager.
    /// </summary>
    [Fact]
    public async Task GetMyLots_ShouldReturnOkWithManagerLots()
    {
        // Arrange
        var lotDto = CreateTestLotDto(Guid.NewGuid());
        var pagedResult = new PagedResult<ParkingLotDto>(new List<ParkingLotDto> { lotDto }, 1, 1, 20);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetParkingLotsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        // Act
        var result = await _controller.GetMyLots(null, null, 1, 20, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that GetMyLot returns 200 OK with the lot details when found.
    /// </summary>
    [Fact]
    public async Task GetMyLot_ShouldReturnOkWithLotDetails()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetParkingLotByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        // Act
        var result = await _controller.GetMyLot(lotId, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var apiResponse = Assert.IsType<ApiResponse<ParkingLotDto>>(okResult.Value);
        apiResponse.Data!.Id.Should().Be(lotId);
    }

    /// <summary>
    /// Tests that UpdateParkingLot updates lot properties and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task UpdateParkingLot_ShouldReturnOkWithUpdatedLot()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId, name: "Updated Lot Name");

        _senderMock
            .Setup(s => s.Send(It.IsAny<UpdateParkingLotCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        var request = new UpdateParkingLotRequest
        {
            Name = "Updated Lot Name",
            Address = "456 New St",
            Latitude = 10.7769m,
            Longitude = 106.7009m
        };

        // Act
        var result = await _controller.UpdateParkingLot(lotId, request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var apiResponse = Assert.IsType<ApiResponse<ParkingLotDto>>(okResult.Value);
        apiResponse.Data!.Name.Should().Be("Updated Lot Name");
    }

    /// <summary>
    /// Tests that ChangeStatus updates the operational status of the lot and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task ChangeStatus_ShouldReturnOkWithNewStatus()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var lotDto = CreateTestLotDto(lotId);

        _senderMock
            .Setup(s => s.Send(It.IsAny<ChangeParkingLotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lotDto);

        var request = new ChangeParkingLotStatusRequest
        {
            Status = "Maintenance",
            Reason = "Power inspection"
        };

        // Act
        var result = await _controller.ChangeStatus(lotId, request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that GetDashboard returns 200 OK with dashboard analytics.
    /// </summary>
    [Fact]
    public async Task GetDashboard_ShouldReturnOkWithDashboardDto()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var dashboardDto = new LotDashboardDto(
            LotId: lotId,
            LotName: "My Lot",
            LotStatus: "Open",
            FromDate: "2026-10-20",
            ToDate: "2026-10-27",
            Occupancy: new LotSlotStatsDto(50, 20, 0, 30, 0, 0, 60.0),
            CheckIns: 100,
            CheckOuts: 70,
            PeakHour: 14,
            PeakHourCheckIns: 25,
            AverageParkingMinutes: 120.0,
            Hourly: Array.Empty<HourlyTrafficDto>(),
            Daily: Array.Empty<DailyTrafficDto>(),
            Floors: Array.Empty<FloorOccupancyDto>(),
            SlotTypes: Array.Empty<SlotTypeUsageDto>(),
            Pricing: null,
            Revenue: null,
            RevenueNote: "Revenue tracking pending payment module");

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetLotDashboardQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dashboardDto);

        // Act
        var result = await _controller.GetDashboard(lotId, null, null, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var apiResponse = Assert.IsType<ApiResponse<LotDashboardDto>>(okResult.Value);
        apiResponse.Data!.CheckIns.Should().Be(100);
    }
}
