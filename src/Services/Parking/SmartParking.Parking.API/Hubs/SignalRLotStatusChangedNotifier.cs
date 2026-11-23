using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.API.Hubs;

public sealed class SignalRLotStatusChangedNotifier(
    IHubContext<ParkingHub, IParkingHubClient> hubContext) : ILotStatusChangedNotifier
{
    public Task NotifyAsync(LotStatusChange change, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public async Task NotifySlotStatusChangedAsync(ParkingSlotDto slot, CancellationToken cancellationToken = default)
    {
        await hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slot);
        await hubContext.Clients.All.SlotStatusChanged(slot);
    }

    public async Task NotifySlotsBatchUpdatedAsync(
        Guid lotId,
        Guid floorId,
        IReadOnlyList<ParkingSlotDto> slots,
        CancellationToken cancellationToken = default)
    {
        await hubContext.Clients.Group($"floor_{floorId}").SlotsBatchUpdated(lotId, floorId, slots);
        await hubContext.Clients.Group($"lot_{lotId}").SlotsBatchUpdated(lotId, floorId, slots);
        await hubContext.Clients.All.SlotsBatchUpdated(lotId, floorId, slots);
    }

    public async Task NotifyFloorStatusChangedAsync(
        Guid floorId,
        IReadOnlyList<ParkingSlotDto> changedSlots,
        int availableCount,
        int totalCount,
        CancellationToken cancellationToken = default)
    {
        foreach (var slot in changedSlots)
        {
            await hubContext.Clients.All.SlotStatusChanged(slot);
        }

        await hubContext.Clients.Group($"floor_{floorId}")
            .FloorCapacityChanged(floorId, availableCount, totalCount);
    }

    /// <summary>
    /// Broadcasts updated floor available and total slot counts to floor subscribers and listeners.
    /// </summary>
    /// <param name="floorId">Floor identifier.</param>
    /// <param name="availableCount">Current available slot count.</param>
    /// <param name="totalCount">Current active slot count on the floor.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task NotifyFloorCapacityChangedAsync(
        Guid floorId,
        int availableCount,
        int totalCount,
        CancellationToken cancellationToken = default)
    {
        await hubContext.Clients.Group($"floor_{floorId}")
            .FloorCapacityChanged(floorId, availableCount, totalCount);
        await hubContext.Clients.All
            .FloorCapacityChanged(floorId, availableCount, totalCount);
    }

    public async Task NotifyFloorLayoutUpdatedAsync(
        Guid lotId,
        Guid floorId,
        CancellationToken cancellationToken = default)
    {
        await hubContext.Clients.Group($"floor_{floorId}").FloorLayoutUpdated(lotId, floorId);
        await hubContext.Clients.Group($"lot_{lotId}").FloorLayoutUpdated(lotId, floorId);
        await hubContext.Clients.All.FloorLayoutUpdated(lotId, floorId);
    }

    public async Task NotifyStaffAssignmentChangedAsync(
        StaffAssignmentChangedNotice notice,
        bool broadcastToAll = true,
        CancellationToken cancellationToken = default)
    {
        var dto = new StaffAssignmentNotificationDto
        {
            StaffUserId = notice.StaffUserId,
            ParkingLotId = notice.ParkingLotId,
            LotName = notice.LotName,
            LotCode = notice.LotCode,
            Note = notice.Note,
            EffectiveTime = notice.EffectiveTime
        };

        await hubContext.Clients.Group($"staff_{notice.StaffUserId}").StaffAssignmentChanged(dto);
        if (broadcastToAll)
        {
            await hubContext.Clients.All.StaffAssignmentChanged(dto);
        }
    }

    /// <summary>
    /// Broadcasts a lightweight dashboard-refresh signal to subscribers listening on a specific parking lot.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="reason">Short change category (e.g., "revenue", "floor", "slot").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous SignalR broadcast.</returns>
    public async Task NotifyDashboardUpdatedAsync(
        Guid lotId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await hubContext.Clients.Group($"lot_{lotId}").DashboardUpdated(lotId, reason);
    }
}

