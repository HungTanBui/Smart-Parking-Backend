using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Hubs;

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
}
