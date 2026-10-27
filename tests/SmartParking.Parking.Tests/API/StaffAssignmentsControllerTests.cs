using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Moq;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.API;

public class StaffAssignmentsControllerTests
{
    private readonly Mock<IStaffAssignmentRepository> _assignmentRepoMock = new();
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IHubContext<ParkingHub, IParkingHubClient>> _hubContextMock = new();
    private readonly Mock<IHubClients<IParkingHubClient>> _hubClientsMock = new();
    private readonly Mock<IParkingHubClient> _clientProxyMock = new();
    private readonly StaffAssignmentsController _controller;

    public StaffAssignmentsControllerTests()
    {
        _hubContextMock.Setup(h => h.Clients).Returns(_hubClientsMock.Object);
        _hubClientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(_clientProxyMock.Object);
        _hubClientsMock.Setup(c => c.All).Returns(_clientProxyMock.Object);

        _controller = new StaffAssignmentsController(
            _assignmentRepoMock.Object,
            _lotRepoMock.Object,
            _slotRepoMock.Object,
            _hubContextMock.Object);
    }

    private void SetUserContext(Guid userId, string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Role, role)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var claimsPrincipal = new ClaimsPrincipal(identity);

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = claimsPrincipal }
        };
    }

    [Fact]
    public async Task GetMyAssignedLots_WhenStaff_ReturnsOnlyAssignedLots()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        SetUserContext(staffId, "Staff");

        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, lot.Id);
        assignment.SetParkingLot(lot);

        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        // Act
        var result = await _controller.GetMyAssignedLots(CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffMyLotsResponse>>(okResult.Value);
        Assert.True(response.Success);
        Assert.False(response.Data!.IsFullAccess);
        Assert.Single(response.Data.AssignedLots);
        Assert.Equal(lot.Id, response.Data.AssignedLots[0].LotId);
        Assert.Equal("Bãi xe Khu A", response.Data.AssignedLots[0].LotName);
    }

    [Fact]
    public async Task GetMyAssignedLots_WhenAdmin_ReturnsAllActiveLotsWithFullAccess()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        SetUserContext(adminId, "Admin");

        var lot1 = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var lot2 = ParkingLot.Create("LOT-02", "Bãi xe Khu B", "456 Đường B", 200);

        _lotRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lot1, lot2 });

        // Act
        var result = await _controller.GetMyAssignedLots(CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffMyLotsResponse>>(okResult.Value);
        Assert.True(response.Success);
        Assert.True(response.Data!.IsFullAccess);
        Assert.Equal(2, response.Data.AssignedLots.Count);
    }

    [Fact]
    public async Task AssignStaff_WhenValid_AddsAssignmentAndBroadcastsSignalR()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        SetUserContext(adminId, "Admin");

        var staffId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment>());

        var request = new AssignStaffRequest
        {
            StaffUserId = staffId,
            ParkingLotId = lot.Id,
            Note = "Phân công ca sáng"
        };

        // Act
        var result = await _controller.AssignStaff(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffAssignmentDto>>(okResult.Value);
        Assert.True(response.Success);
        Assert.Equal(lot.Id, response.Data!.ParkingLotId);
        Assert.Equal(staffId, response.Data.StaffUserId);

        _assignmentRepoMock.Verify(r => r.AddAsync(It.IsAny<StaffAssignment>(), It.IsAny<CancellationToken>()), Times.Once);
        _clientProxyMock.Verify(c => c.StaffAssignmentChanged(It.Is<StaffAssignmentNotificationDto>(n =>
            n.StaffUserId == staffId && n.ParkingLotId == lot.Id)), Times.AtLeastOnce);
    }

    [Fact]
    public async Task TransferStaff_WhenValid_DeactivatesPreviousAndCreatesNewAndBroadcastsSignalR()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        SetUserContext(adminId, "Admin");

        var staffId = Guid.NewGuid();
        var oldLot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var targetLot = ParkingLot.Create("LOT-02", "Bãi xe Khu B", "456 Đường B", 200);

        var previousAssignment = StaffAssignment.Create(staffId, oldLot.Id);
        previousAssignment.SetParkingLot(oldLot);

        _lotRepoMock.Setup(r => r.GetByIdAsync(targetLot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetLot);
        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { previousAssignment });

        var request = new TransferStaffRequest
        {
            StaffUserId = staffId,
            TargetLotId = targetLot.Id,
            Note = "Điều chuyển sang bãi B do thiếu người"
        };

        // Act
        var result = await _controller.TransferStaff(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffAssignmentDto>>(okResult.Value);
        Assert.True(response.Success);
        Assert.Equal(targetLot.Id, response.Data!.ParkingLotId);

        // Đảm bảo phân công cũ đã bị đóng
        Assert.False(previousAssignment.IsActive);
        Assert.NotNull(previousAssignment.AssignedTo);
        _assignmentRepoMock.Verify(r => r.UpdateAsync(previousAssignment, It.IsAny<CancellationToken>()), Times.Once);

        // Đảm bảo phân công mới được lưu
        _assignmentRepoMock.Verify(r => r.AddAsync(It.IsAny<StaffAssignment>(), It.IsAny<CancellationToken>()), Times.Once);

        // Đảm bảo SignalR event được phát đi
        _clientProxyMock.Verify(c => c.StaffAssignmentChanged(It.Is<StaffAssignmentNotificationDto>(n =>
            n.StaffUserId == staffId && n.ParkingLotId == targetLot.Id)), Times.AtLeastOnce);
    }
}
