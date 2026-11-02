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
using SmartParking.Shared.Contracts.Errors;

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

    private void SetUserContext(Guid userId, string? role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString())
        };
        if (role != null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }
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
        SetUserContext(staffId, null);

        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, lot.Id);
        assignment.SetParkingLot(lot);

        _slotRepoMock.Setup(s => s.CountByLotAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(50);
        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        // Act
        var result = await _controller.GetMyAssignedLots(CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffMyLotsResponse>>(okResult.Value);
        Assert.True(response.Success);
        Assert.False(response.Data!.IsFullAccess);
        Assert.Equal("Staff", response.Data.Role);
        Assert.Single(response.Data.AssignedLots);
        Assert.Equal(50, response.Data.AssignedLots[0].TotalCapacity);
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

        _slotRepoMock.Setup(s => s.CountByLotAsync(lot1.Id, It.IsAny<CancellationToken>())).ReturnsAsync(80);
        _slotRepoMock.Setup(s => s.CountByLotAsync(lot2.Id, It.IsAny<CancellationToken>())).ReturnsAsync(0);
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
        Assert.Equal(80, response.Data.AssignedLots[0].TotalCapacity);
        Assert.Equal(lot2.TotalCapacity, response.Data.AssignedLots[1].TotalCapacity);
    }

    [Fact]
    public async Task GetAssignments_ReturnsMappedDtosWithAndWithoutLotNavigation()
    {
        var adminId = Guid.NewGuid();
        SetUserContext(adminId, "Admin");

        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var a1 = StaffAssignment.Create(Guid.NewGuid(), lot.Id);
        a1.SetParkingLot(lot);
        var a2 = StaffAssignment.Create(Guid.NewGuid(), Guid.NewGuid());

        _assignmentRepoMock
            .Setup(r => r.GetAllAssignmentsAsync(null, null, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { a1, a2 });

        var result = await _controller.GetAssignments(null, null, true, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<List<StaffAssignmentDto>>>(okResult.Value);
        Assert.Equal(2, response.Data!.Count);
        Assert.Equal("Bãi xe Khu A", response.Data[0].LotName);
        Assert.Equal(string.Empty, response.Data[1].LotName);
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

    [Fact]
    public async Task GetMyAssignedLots_WhenUserIdMissing_ReturnsUnauthorized()
    {
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.GetMyAssignedLots(CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.Unauthorized);
    }

    [Fact]
    public async Task GetMyAssignedLots_WhenAssignmentHasNullLot_SkipsAssignment()
    {
        var staffId = Guid.NewGuid();
        SetUserContext(staffId, "Staff");

        var assignment = StaffAssignment.Create(staffId, Guid.NewGuid()); // no lot set

        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var result = await _controller.GetMyAssignedLots(CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffMyLotsResponse>>(okResult.Value);
        Assert.Empty(response.Data!.AssignedLots);
    }

    [Fact]
    public async Task AssignStaff_WhenEmptyIds_ReturnsBadRequest()
    {
        var request = new AssignStaffRequest { StaffUserId = Guid.Empty, ParkingLotId = Guid.Empty };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.AssignStaff(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.BadRequest);
    }

    [Fact]
    public async Task AssignStaff_WhenLotNotFound_ReturnsNotFound()
    {
        var lotId = Guid.NewGuid();
        _lotRepoMock.Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var request = new AssignStaffRequest { StaffUserId = Guid.NewGuid(), ParkingLotId = lotId };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.AssignStaff(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.NotFound);
    }

    [Fact]
    public async Task AssignStaff_WhenAlreadyAssigned_ReturnsBadRequest()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var staffId = Guid.NewGuid();
        var assignment = StaffAssignment.Create(staffId, lot.Id);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var request = new AssignStaffRequest { StaffUserId = staffId, ParkingLotId = lot.Id };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.AssignStaff(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.BadRequest);
        appError.ErrorCode.Should().Be("STAFF_ALREADY_ASSIGNED");
    }

    [Fact]
    public async Task TransferStaff_WhenEmptyIds_ReturnsBadRequest()
    {
        var request = new TransferStaffRequest { StaffUserId = Guid.Empty, TargetLotId = Guid.Empty };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.TransferStaff(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.BadRequest);
    }

    [Fact]
    public async Task TransferStaff_WhenTargetLotNotFound_ReturnsNotFound()
    {
        var targetLotId = Guid.NewGuid();
        _lotRepoMock.Setup(r => r.GetByIdAsync(targetLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var request = new TransferStaffRequest { StaffUserId = Guid.NewGuid(), TargetLotId = targetLotId };

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.TransferStaff(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.NotFound);
    }

    [Fact]
    public async Task RevokeAssignment_WhenNotFound_ReturnsNotFound()
    {
        var id = Guid.NewGuid();
        _assignmentRepoMock.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StaffAssignment?)null);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.RevokeAssignment(id, null, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.NotFound);
    }

    [Fact]
    public async Task RevokeAssignment_WhenValid_DeactivatesAndBroadcasts()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var assignment = StaffAssignment.Create(staffId, lotId);

        _assignmentRepoMock.Setup(r => r.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        var request = new RevokeAssignmentRequest { Note = "Hết ca trực" };

        var result = await _controller.RevokeAssignment(assignment.Id, request, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<bool>>(okResult.Value);
        Assert.True(response.Data);
        Assert.False(assignment.IsActive);
        _assignmentRepoMock.Verify(r => r.UpdateAsync(assignment, It.IsAny<CancellationToken>()), Times.Once);
        _clientProxyMock.Verify(c => c.StaffAssignmentChanged(It.Is<StaffAssignmentNotificationDto>(n =>
            n.StaffUserId == staffId && n.Note == "Hết ca trực")), Times.AtLeastOnce);
    }

    [Fact]
    public async Task RevokeAssignment_WithNullRequest_UsesDefaultNote()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var assignment = StaffAssignment.Create(staffId, lotId);

        _assignmentRepoMock.Setup(r => r.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        var result = await _controller.RevokeAssignment(assignment.Id, null, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<bool>>(okResult.Value);
        Assert.True(response.Data);
        Assert.False(assignment.IsActive);
    }

    [Fact]
    public async Task TransferStaff_WhenValid_ClosesPreviousAndAssignsNew()
    {
        var adminId = Guid.NewGuid();
        SetUserContext(adminId, "Admin");

        var staffId = Guid.NewGuid();
        var currentLotId = Guid.NewGuid();
        var targetLot = ParkingLot.Create("LOT-TARGET", "Bãi xe mới", "456 Đường B", 150);
        var prevAssignment = StaffAssignment.Create(staffId, currentLotId);

        _lotRepoMock.Setup(r => r.GetByIdAsync(targetLot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetLot);

        _assignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { prevAssignment });

        var request = new TransferStaffRequest
        {
            StaffUserId = staffId,
            TargetLotId = targetLot.Id,
            Note = "Chuyển ca tối"
        };

        var result = await _controller.TransferStaff(request, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffAssignmentDto>>(okResult.Value);
        Assert.True(response.Success);
        Assert.False(prevAssignment.IsActive);
        _assignmentRepoMock.Verify(r => r.UpdateAsync(prevAssignment, It.IsAny<CancellationToken>()), Times.Once);
        _assignmentRepoMock.Verify(r => r.AddAsync(It.Is<StaffAssignment>(a => a.ParkingLotId == targetLot.Id && a.StaffUserId == staffId), It.IsAny<CancellationToken>()), Times.Once);
        _clientProxyMock.Verify(c => c.StaffAssignmentChanged(It.Is<StaffAssignmentNotificationDto>(n =>
            n.StaffUserId == staffId && n.ParkingLotId == targetLot.Id)), Times.AtLeastOnce);
    }

    [Fact]
    public async Task GetMyAssignedLots_WhenManager_ReturnsFullAccess()
    {
        var managerId = Guid.NewGuid();
        SetUserContext(managerId, "Manager");

        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        var inactiveLot = ParkingLot.Create("LOT-02", "Bãi xe Ngưng", "456 Đường B", 100);
        inactiveLot.Deactivate(managerId);
        _lotRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { lot, inactiveLot });

        var result = await _controller.GetMyAssignedLots(CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<StaffMyLotsResponse>>(okResult.Value);
        Assert.True(response.Data!.IsFullAccess);
        Assert.Single(response.Data.AssignedLots);
    }
}
