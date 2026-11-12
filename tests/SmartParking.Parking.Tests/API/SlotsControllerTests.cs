using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;
using SmartParking.Parking.Application.Features.Slots.Queries.GetSlotsByFloor;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Unit tests for <see cref="SlotsController"/> testing query endpoints, and status updates.
/// </summary>
public class SlotsControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IHubContext<ParkingHub, IParkingHubClient>> _hubContextMock = new();
    private readonly Mock<IHubClients<IParkingHubClient>> _hubClientsMock = new();
    private readonly Mock<IParkingHubClient> _clientProxyMock = new();
    private readonly SlotsController _controller;

    /// <summary>
    /// Initializes mocks and controller under test.
    /// </summary>
    public SlotsControllerTests()
    {
        _hubContextMock.Setup(h => h.Clients).Returns(_hubClientsMock.Object);
        _hubClientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(_clientProxyMock.Object);
        _hubClientsMock.Setup(c => c.All).Returns(_clientProxyMock.Object);

        _controller = new SlotsController(_senderMock.Object);
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
    }

    /// <summary>
    /// Verifies that GetFacilityInfo returns 200 OK with facility statistics.
    /// </summary>
    [Fact]
    public async Task GetFacilityInfo_ShouldReturnOkWithData()
    {
        var facilityDto = new ParkingFacilityInfoDto(
            Guid.NewGuid(), "LOT-01", "Smart Central Lot", "123 Street", 4, 100, 50, 40, 5, 5,
            100f, 60f, 15f, new List<ParkingFloorSummaryDto>()
        );

        _senderMock.Setup(s => s.Send(It.IsAny<GetFacilityInfoQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(facilityDto);

        var result = await _controller.GetFacilityInfo(CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Verifies that GetSlots returns 200 OK with the list of parking slots.
    /// </summary>
    [Fact]
    public async Task GetSlots_WithOptionalFloor_ShouldReturnOk()
    {
        var slots = new List<ParkingSlotDto>
        {
            new(Guid.NewGuid(), "A-01", Guid.NewGuid(), Guid.NewGuid(), "Z1", "Zone 1", 1, SlotStatus.Available, SlotType.Standard, true, 0, 0, 0, 0, null, null, null, DateTime.UtcNow)
        };

        _senderMock.Setup(s => s.Send(It.IsAny<GetAllSlotsQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(slots);

        var result = await _controller.GetSlots(1, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Verifies that GetSlotsByFloorNumber returns 200 OK.
    /// </summary>
    [Fact]
    public async Task GetSlotsByFloorNumber_ShouldReturnOk()
    {
        var slots = new List<ParkingSlotDto>();
        _senderMock.Setup(s => s.Send(It.IsAny<GetAllSlotsQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(slots);

        var result = await _controller.GetSlotsByFloorNumber(2, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Verifies that GetSlotsByFloor returns 200 OK.
    /// </summary>
    [Fact]
    public async Task GetSlotsByFloor_ShouldReturnOk()
    {
        var floorId = Guid.NewGuid();
        var slots = new List<ParkingSlotDto>();
        _senderMock.Setup(s => s.Send(It.Is<GetSlotsByFloorQuery>(q => q.FloorId == floorId), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(slots);

        var result = await _controller.GetSlotsByFloor(floorId, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Verifies that UpdateSlotStatus broadcasts updates via SignalR and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task UpdateSlotStatus_ShouldBroadcastSignalRAndReturnOk()
    {
        var slotCode = "A-01";
        var floorId = Guid.NewGuid();
        var updatedDto = new ParkingSlotDto(
            Guid.NewGuid(), slotCode, floorId, Guid.NewGuid(), "Z1", "Zone 1", 1,
            SlotStatus.Occupied, SlotType.Standard, false, 0, 0, 0, 0, "51A-99999", null, null, DateTime.UtcNow
        );

        // The caller from the token goes into the command (lot check, audit, and real-time notification happen in the handler)
        var notifier = new SignalRLotStatusChangedNotifier(_hubContextMock.Object);
        _senderMock.Setup(s => s.Send(It.Is<UpdateSlotStatusCommand>(c => c.Caller != null && c.Caller.IsStaff), It.IsAny<CancellationToken>()))
                   .Returns<UpdateSlotStatusCommand, CancellationToken>(async (_, ct) =>
                   {
                       await notifier.NotifySlotStatusChangedAsync(updatedDto, ct);
                       return updatedDto;
                   });

        var staffId = Guid.NewGuid();
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, staffId.ToString()), new Claim(ClaimTypes.Role, "Staff")], "TestAuth"));

        var request = new UpdateSlotStatusRequest(
            SlotStatus.Occupied,
            "51A-99999",
            "Car parked"
        );

        var result = await _controller.UpdateSlotStatus(slotCode, request, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        _clientProxyMock.Verify(c => c.SlotStatusChanged(updatedDto), Times.Exactly(2));
    }
}
