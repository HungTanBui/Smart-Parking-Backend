using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.API.DTOs;

using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using Xunit;

namespace SmartParking.Session.Tests;

public class SessionsControllerStaffAuthorizationTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotGatewayMock = new();
    private readonly SessionsController _controller;

    public SessionsControllerStaffAuthorizationTests()
    {
        var lotAccessHandler = new EnsureLotAccessCommandHandler(_parkingLotGatewayMock.Object);
        var sessionAccessHandler = new EnsureSessionAccessCommandHandler(_senderMock.Object);
        _senderMock.Setup(s => s.Send(It.IsAny<EnsureLotAccessCommand>(), It.IsAny<CancellationToken>()))
            .Returns<EnsureLotAccessCommand, CancellationToken>((cmd, ct) => lotAccessHandler.Handle(cmd, ct));
        _senderMock.Setup(s => s.Send(It.IsAny<EnsureSessionAccessCommand>(), It.IsAny<CancellationToken>()))
            .Returns<EnsureSessionAccessCommand, CancellationToken>((cmd, ct) => sessionAccessHandler.Handle(cmd, ct));

        _controller = new SessionsController(_senderMock.Object);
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
    public async Task ConfirmCheckIn_WhenStaffNotAssignedToLot_Returns403Forbidden()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var targetLotId = Guid.NewGuid();
        SetUserContext(staffId, "Staff");

        _parkingLotGatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(staffId, targetLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(
                false,
                "Nhân viên không được phân công trực tại bãi đỗ xe này (STAFF_NOT_ASSIGNED_TO_LOT).",
                null));

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            LotId = targetLotId
        };

        // Act
        var ex = await Assert.ThrowsAsync<ForbiddenException>(() => _controller.ConfirmCheckIn(request, CancellationToken.None));


        // Assert: 403, told apart by errorCode instead of text inside the message
        ex.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.Forbidden);
        ex.ErrorCode.Should().Be(ErrorCodes.StaffNotAssignedToLot);

    }

    [Fact]
    public async Task ConfirmCheckOut_WhenStaffNotAssignedToLot_Returns403Forbidden()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var targetLotId = Guid.NewGuid();
        SetUserContext(staffId, "Staff");

        _parkingLotGatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(staffId, targetLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(
                false,
                "Nhân viên không được phân công trực tại bãi đỗ xe này (STAFF_NOT_ASSIGNED_TO_LOT).",
                null));

        var request = new CheckOutFormRequest
        {
            ExitLicensePlate = "51K-882.99",
            LotId = targetLotId
        };

        // Act
        var ex = await Assert.ThrowsAsync<ForbiddenException>(() => _controller.ConfirmCheckOut(request, CancellationToken.None));


        // Assert: 403, told apart by errorCode instead of text inside the message
        ex.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.Forbidden);
        ex.ErrorCode.Should().Be(ErrorCodes.StaffNotAssignedToLot);

    }

    [Fact]
    public async Task ConfirmCheckIn_WhenAdmin_BypassesStaffAssignmentCheck()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var targetLotId = Guid.NewGuid();
        SetUserContext(adminId, "Admin");

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            LotId = targetLotId
        };

        var session = SmartParking.Session.Domain.Entities.ParkingSession.CreateCheckIn(
            Guid.NewGuid(),
            targetLotId,
            Guid.NewGuid(),
            "G-A01",
            "51K-882.99",
            "entry-full.jpg",
            "entry-plate.jpg",
            95.0,
            true,
            SmartParking.Session.Domain.ValueObjects.SessionPricingSnapshot.Default);

        _senderMock.Setup(s => s.Send(It.IsAny<SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn.ConfirmCheckInCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SmartParking.Session.Application.DTOs.ParkingSessionDto.From(session));

        // Act
        var result = await _controller.ConfirmCheckIn(request, CancellationToken.None);

        // Assert
        var createdResult = Assert.IsType<ObjectResult>(result);
        createdResult.StatusCode.Should().Be(StatusCodes.Status201Created);

        // Verify gRPC was NOT called for Admin
        _parkingLotGatewayMock.Verify(g => g.CheckStaffLotAssignmentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmCheckIn_WhenUnauthenticated_Returns401Unauthorized()
    {
        // Arrange - No user context set on controller
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            LotId = Guid.NewGuid()
        };

        // Act
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => _controller.ConfirmCheckIn(request, CancellationToken.None));

        // Assert

        ex.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.Unauthorized);

    }

    [Fact]
    public async Task ConfirmCheckOut_WhenUnauthenticated_Returns401Unauthorized()
    {
        // Arrange - No user context set on controller
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        var request = new CheckOutFormRequest
        {
            ExitLicensePlate = "51K-882.99",
            LotId = Guid.NewGuid()
        };

        // Act
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => _controller.ConfirmCheckOut(request, CancellationToken.None));

        // Assert

        ex.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.Unauthorized);

    }
    [Fact]
    public async Task GetSessionHistory_WhenStaffSendsNoLotId_Returns400LotIdRequired()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        SetUserContext(staffId, "Staff");

        // Act - Staff calls GetSessionHistory without lotId; the lot is now a required input for operators (C1)
        var ex = await Assert.ThrowsAsync<BadRequestException>(() => _controller.GetSessionHistory(search: null, status: null, lotId: null, page: 1, pageSize: 20, CancellationToken.None));


        // Assert: 400, told apart by errorCode instead of text inside the message
        ex.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.BadRequest);
        ex.ErrorCode.Should().Be(ErrorCodes.LotIdRequired);

    }
}
