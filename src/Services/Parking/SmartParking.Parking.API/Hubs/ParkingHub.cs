using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.API.Hubs;

public interface IParkingHubClient
{
    Task SlotStatusChanged(ParkingSlotDto slot);
    Task SlotsBatchUpdated(Guid lotId, Guid floorId, IEnumerable<ParkingSlotDto> slots);
    Task FloorCapacityChanged(Guid floorId, int availableCount, int totalCount);
    Task FloorLayoutUpdated(Guid lotId, Guid floorId);
    Task StaffAssignmentChanged(StaffAssignmentNotificationDto notification);
    Task DashboardUpdated(Guid lotId, string reason);
}

public class StaffAssignmentNotificationDto
{
    public Guid StaffUserId { get; set; }
    public Guid ParkingLotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public string LotCode { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTimeOffset EffectiveTime { get; set; }
}

public class ParkingHub : Hub<IParkingHubClient>
{
    /// <summary>
    /// Adds the current client connection to a real-time group for a specific parking lot.
    /// </summary>
    /// <param name="lotId">The unique identifier of the parking lot.</param>
    /// <returns>A task representing the asynchronous hub operation.</returns>
    public async Task JoinLotGroup(string lotId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"lot_{lotId}");
    }

    /// <summary>
    /// Removes the current client connection from a real-time parking lot group.
    /// </summary>
    /// <param name="lotId">The unique identifier of the parking lot.</param>
    /// <returns>A task representing the asynchronous hub operation.</returns>
    public async Task LeaveLotGroup(string lotId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"lot_{lotId}");
    }

    /// <summary>
    /// Adds the current client connection to a real-time group for a specific parking floor.
    /// </summary>
    /// <param name="floorId">The unique identifier of the floor.</param>
    /// <returns>A task representing the asynchronous hub operation.</returns>
    public async Task JoinFloorGroup(string floorId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"floor_{floorId}");
    }

    /// <summary>
    /// Removes the current client connection from a real-time parking floor group.
    /// </summary>
    /// <param name="floorId">The unique identifier of the floor.</param>
    /// <returns>A task representing the asynchronous hub operation.</returns>
    public async Task LeaveFloorGroup(string floorId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"floor_{floorId}");
    }

    /// <summary>
    /// Adds the current client connection to a personal staff notification group for real-time live transfer alerts.
    /// </summary>
    /// <param name="staffUserId">The staff user ID.</param>
    /// <returns>A task representing the asynchronous hub operation.</returns>
    public async Task JoinStaffGroup(string staffUserId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"staff_{staffUserId}");
    }

    /// <summary>
    /// Removes the current client connection from a personal staff notification group.
    /// </summary>
    /// <param name="staffUserId">The staff user ID.</param>
    /// <returns>A task representing the asynchronous hub operation.</returns>
    public async Task LeaveStaffGroup(string staffUserId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"staff_{staffUserId}");
    }
}

