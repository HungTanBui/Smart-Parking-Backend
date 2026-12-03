using System.Collections.Concurrent;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>Records the status changes the handlers report, so tests can check the hook is called.</summary>
public class RecordingLotStatusNotifier : ILotStatusChangedNotifier
{
    public ConcurrentQueue<LotStatusChange> Changes { get; } = new();
    public ConcurrentQueue<ParkingSlotDto> SlotChanges { get; } = new();
    public ConcurrentQueue<(Guid FloorId, int AvailableCount, int TotalCount)> FloorCapacityChanges { get; } = new();

    public Task NotifyAsync(LotStatusChange change, CancellationToken cancellationToken = default)
    {
        Changes.Enqueue(change);
        return Task.CompletedTask;
    }

    public Task NotifySlotStatusChangedAsync(ParkingSlotDto slot, CancellationToken cancellationToken = default)
    {
        SlotChanges.Enqueue(slot);
        return Task.CompletedTask;
    }

    public Task NotifyFloorCapacityChangedAsync(Guid floorId, int availableCount, int totalCount, CancellationToken cancellationToken = default)
    {
        FloorCapacityChanges.Enqueue((floorId, availableCount, totalCount));
        return Task.CompletedTask;
    }
}
