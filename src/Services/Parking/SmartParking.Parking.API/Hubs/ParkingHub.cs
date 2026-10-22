using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.API.Hubs;

public interface IParkingHubClient
{
    Task SlotStatusChanged(ParkingSlotDto slot);
    Task SlotsBatchUpdated(Guid lotId, Guid floorId, IEnumerable<ParkingSlotDto> slots);
    Task FloorCapacityChanged(Guid floorId, int availableCount, int totalCount);
    Task FloorLayoutUpdated(Guid lotId, Guid floorId);
}

public class ParkingHub : Hub<IParkingHubClient>
{
    public async Task JoinLotGroup(string lotId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"lot_{lotId}");
    }

    public async Task LeaveLotGroup(string lotId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"lot_{lotId}");
    }

    public async Task JoinFloorGroup(string floorId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"floor_{floorId}");
    }

    public async Task LeaveFloorGroup(string floorId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"floor_{floorId}");
    }
}
