using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Moq;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Responses;
using System.Security.Claims;
using Xunit;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for ReservationsController ensuring correct HTTP status codes (200 OK, 201 Created) and JSON slimming.
/// </summary>
public class ReservationsControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IHubContext<ParkingHub, IParkingHubClient>> _hubContextMock = new();
    private readonly Mock<IHubClients<IParkingHubClient>> _hubClientsMock = new();
    private readonly Mock<IParkingHubClient> _clientProxyMock = new();
    private readonly ReservationsController _controller;
    private readonly Guid _userId = Guid.NewGuid();

    public ReservationsControllerTests()
    {
        _hubContextMock.Setup(h => h.Clients).Returns(_hubClientsMock.Object);
        _hubClientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(_clientProxyMock.Object);
        _hubClientsMock.Setup(c => c.All).Returns(_clientProxyMock.Object);

        _controller = new ReservationsController(
            _senderMock.Object,
            _slotRepoMock.Object,
            _hubContextMock.Object);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, _userId.ToString()),
            new(ClaimTypes.Role, "Customer")
        };
        var identity = new ClaimsIdentity(claims, "TestAuthType");
        var principal = new ClaimsPrincipal(identity);

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };
    }

    [Fact]
    public async Task CreatePendingReservation_WhenSuccessful_ShouldReturn201Created()
    {
        // Arrange
        var request = new CreateReservationRequest(
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var returnedDto = new ReservationDto(
            Id: Guid.NewGuid(),
            ReservationCode: "RES-20261104-123456",
            ParkingLotId: request.ParkingLotId,
            SlotId: request.SlotId!.Value,
            SlotCode: "A-01",
            PlateNumber: request.PlateNumber,
            VehicleType: "car4",
            StartTime: request.StartTime,
            EndTime: request.EndTime,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(15),
            RemainingHoldSeconds: 900,
            Status: "Pending",
            TotalAmount: 30_000L
        );

        _senderMock
            .Setup(s => s.Send(It.IsAny<CreatePendingReservationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(returnedDto);

        var slot = ParkingSlot.Create(request.ParkingLotId, floorId, zoneId, "A-01", 1, 0, 0, 0, 0);
        _slotRepoMock
            .Setup(s => s.GetByIdAsync(request.SlotId!.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        // Act
        var result = await _controller.CreatePendingReservation(request, CancellationToken.None);

        // Assert
        result.Should().BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status201Created);

        var response = objectResult.Value as ApiResponse<ReservationDto>;
        response.Should().NotBeNull();
        response!.Success.Should().BeTrue();
        response.Data.Should().NotBeNull();
        response.Data!.ReservationCode.Should().Be("RES-20261104-123456");
        response.Data.RemainingHoldSeconds.Should().Be(900);
        response.Data.TotalAmount.Should().Be(30_000L);

        // Verify SignalR broadcast
        _clientProxyMock.Verify(c => c.SlotStatusChanged(It.IsAny<ParkingSlotDto>()), Times.Exactly(2));
    }

    [Fact]
    public async Task GetReservationById_WhenFound_ShouldReturn200OK()
    {
        // Arrange
        var resId = Guid.NewGuid();
        var returnedDto = new ReservationDto(
            Id: resId,
            ReservationCode: "RES-20261104-123456",
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2),
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(15),
            RemainingHoldSeconds: 850,
            Status: "Pending",
            TotalAmount: 30_000L
        );

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetReservationByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(returnedDto);

        // Act
        var result = await _controller.GetReservationById(resId, CancellationToken.None);

        // Assert
        result.Should().BeOfType<OkObjectResult>();
        var okResult = (OkObjectResult)result;
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);

        var response = okResult.Value as ApiResponse<ReservationDto>;
        response.Should().NotBeNull();
        response!.Data!.Id.Should().Be(resId);
    }

    [Fact]
    public async Task GetActiveReservation_WhenCalled_ShouldReturn200OK()
    {
        // Arrange
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetActiveReservationByUserQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ReservationDto?)null);

        // Act
        var result = await _controller.GetActiveReservation(CancellationToken.None);

        // Assert
        result.Should().BeOfType<OkObjectResult>();
        var okResult = (OkObjectResult)result;
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);

        var response = okResult.Value as ApiResponse<ReservationDto?>;
        response.Should().NotBeNull();
        response!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task CancelReservation_WhenCalled_ShouldReturn200OK()
    {
        // Arrange
        var resId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var returnedDto = new ReservationDto(
            Id: resId,
            ReservationCode: "RES-20261104-123456",
            ParkingLotId: lotId,
            SlotId: slotId,
            SlotCode: "A-01",
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2),
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(15),
            RemainingHoldSeconds: 0,
            Status: "Cancelled",
            TotalAmount: 30_000L
        );

        var cancelResult = new CancelReservationResult(
            new CancelReservationResponseData
            {
                BookingId = "RES-20261104-123456",
                Status = "CANCELLED",
                RefundStatus = "FULL_REFUND",
                RefundAmount = 30_000,
                CancelledAt = DateTime.UtcNow
            },
            ErrorCodes.MSG_RESERVATION_CANCEL_FULL_REFUND,
            slotId,
            floorId,
            returnedDto);

        _senderMock
            .Setup(s => s.Send(It.IsAny<CancelReservationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cancelResult);

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A-01", 1, 0, 0, 0, 0);
        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        // Act
        var result = await _controller.CancelReservation(resId, CancellationToken.None);

        // Assert
        result.Should().BeOfType<OkObjectResult>();
        var okResult = (OkObjectResult)result;
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);

        var response = okResult.Value as ApiResponse<ReservationDto>;
        response.Should().NotBeNull();
        response!.Data!.Status.Should().Be("Cancelled");

        // Verify SignalR broadcast for available slot
        _clientProxyMock.Verify(c => c.SlotStatusChanged(It.IsAny<ParkingSlotDto>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CancelBooking_WhenCalled_ShouldReturn200OKWithCancelReservationResponseData()
    {
        // Arrange
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var bookingId = "BK-992811";
        var cancelResult = new CancelReservationResult(
            new CancelReservationResponseData
            {
                BookingId = bookingId,
                Status = "CANCELLED",
                RefundStatus = "FULL_REFUND",
                RefundAmount = 550_000,
                CancelledAt = DateTime.UtcNow
            },
            ErrorCodes.MSG_RESERVATION_CANCEL_FULL_REFUND,
            slotId,
            floorId,
            null!);

        _senderMock
            .Setup(s => s.Send(It.IsAny<CancelReservationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cancelResult);

        var slot = ParkingSlot.Create(Guid.NewGuid(), floorId, Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);
        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        // Act
        var result = await _controller.CancelBooking(bookingId, new CancelReservationRequest("Đổi lịch trình"), CancellationToken.None);

        // Assert
        result.Should().BeOfType<OkObjectResult>();
        var okResult = (OkObjectResult)result;
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);

        var response = okResult.Value as ApiResponse<CancelReservationResponseData>;
        response.Should().NotBeNull();
        response!.Data!.BookingId.Should().Be(bookingId);
        response.Data.RefundStatus.Should().Be("FULL_REFUND");
        response.Data.RefundAmount.Should().Be(550_000);
        response.Message.Should().Be(ErrorCodes.MSG_RESERVATION_CANCEL_FULL_REFUND);

        _clientProxyMock.Verify(c => c.SlotStatusChanged(It.IsAny<ParkingSlotDto>()), Times.Exactly(2));
    }

    [Fact]
    public void ReservationDto_ShouldNotContainUnnecessaryFields_AdheringToJsonSlimming()
    {
        // Verify JSON Slimming: DTO type should NOT have UserId, RowVersion, CreatedAt, UpdatedAt, DeletedAt
        var properties = typeof(ReservationDto).GetProperties().Select(p => p.Name).ToList();

        properties.Should().NotContain("UserId");
        properties.Should().NotContain("RowVersion");
        properties.Should().NotContain("CreatedAt");
        properties.Should().NotContain("UpdatedAt");
        properties.Should().NotContain("DeletedAt");
        properties.Should().NotContain("FloorId");
        properties.Should().NotContain("ZoneId");

        // Ensure key fields exist
        properties.Should().Contain(nameof(ReservationDto.ReservationCode));
        properties.Should().Contain(nameof(ReservationDto.TotalAmount));
        properties.Should().Contain(nameof(ReservationDto.RemainingHoldSeconds));
    }
}
