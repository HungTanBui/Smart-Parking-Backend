using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Parking.Tests.API;

public class ParkingHubTests
{
    private readonly Mock<IGroupManager> _groupsMock = new();
    private readonly Mock<HubCallerContext> _contextMock = new();
    private readonly ParkingHub _hub;

    public ParkingHubTests()
    {
        _contextMock.Setup(c => c.ConnectionId).Returns("conn-12345");
        _hub = new ParkingHub
        {
            Groups = _groupsMock.Object,
            Context = _contextMock.Object
        };
    }

    [Fact]
    public async Task JoinLotGroup_ShouldAddConnectionToLotGroup()
    {
        await _hub.JoinLotGroup("lot-1");

        _groupsMock.Verify(g => g.AddToGroupAsync("conn-12345", "lot_lot-1", default), Times.Once);
    }

    [Fact]
    public async Task LeaveLotGroup_ShouldRemoveConnectionFromLotGroup()
    {
        await _hub.LeaveLotGroup("lot-1");

        _groupsMock.Verify(g => g.RemoveFromGroupAsync("conn-12345", "lot_lot-1", default), Times.Once);
    }

    [Fact]
    public async Task JoinFloorGroup_ShouldAddConnectionToFloorGroup()
    {
        await _hub.JoinFloorGroup("floor-2");

        _groupsMock.Verify(g => g.AddToGroupAsync("conn-12345", "floor_floor-2", default), Times.Once);
    }

    [Fact]
    public async Task LeaveFloorGroup_ShouldRemoveConnectionFromFloorGroup()
    {
        await _hub.LeaveFloorGroup("floor-2");

        _groupsMock.Verify(g => g.RemoveFromGroupAsync("conn-12345", "floor_floor-2", default), Times.Once);
    }

    [Fact]
    public async Task NotifyDashboardUpdatedAsync_SendsDashboardUpdatedToLotGroupOnly()
    {
        var lotId = Guid.NewGuid();
        var hubContextMock = new Mock<IHubContext<ParkingHub, IParkingHubClient>>();
        var clientsMock = new Mock<IHubClients<IParkingHubClient>>();
        var groupClientMock = new Mock<IParkingHubClient>();
        var allClientMock = new Mock<IParkingHubClient>();

        hubContextMock.SetupGet(h => h.Clients).Returns(clientsMock.Object);
        clientsMock.Setup(c => c.Group($"lot_{lotId}")).Returns(groupClientMock.Object);
        clientsMock.SetupGet(c => c.All).Returns(allClientMock.Object);

        var notifier = new SignalRLotStatusChangedNotifier(hubContextMock.Object);

        await notifier.NotifyDashboardUpdatedAsync(lotId, "revenue");

        groupClientMock.Verify(c => c.DashboardUpdated(lotId, "revenue"), Times.Once);
        allClientMock.Verify(c => c.DashboardUpdated(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task NotifyLotRevenueChanged_WhenValidLotId_DispatchesNotifierAndReturnsTrue()
    {
        var lotId = Guid.NewGuid();
        var notifierMock = new Mock<ILotStatusChangedNotifier>();
        var service = new ParkingLotGrpcService(
            Mock.Of<ISender>(),
            NullLogger<ParkingLotGrpcService>.Instance,
            notifierMock.Object);

        var response = await service.NotifyLotRevenueChanged(
            new NotifyLotRevenueChangedRequest { ParkingLotId = lotId.ToString(), Reason = "cash_payment" },
            new TestServerCallContext());

        Assert.True(response.Notified);
        notifierMock.Verify(
            n => n.NotifyDashboardUpdatedAsync(lotId, "cash_payment", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task NotifyLotRevenueChanged_WhenInvalidOrEmptyLotId_ReturnsFalseWithoutNotifying(string lotIdInput)
    {
        var notifierMock = new Mock<ILotStatusChangedNotifier>();
        var service = new ParkingLotGrpcService(
            Mock.Of<ISender>(),
            NullLogger<ParkingLotGrpcService>.Instance,
            notifierMock.Object);

        var response = await service.NotifyLotRevenueChanged(
            new NotifyLotRevenueChangedRequest { ParkingLotId = lotIdInput, Reason = "revenue" },
            new TestServerCallContext());

        Assert.False(response.Notified);
        notifierMock.Verify(
            n => n.NotifyDashboardUpdatedAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
