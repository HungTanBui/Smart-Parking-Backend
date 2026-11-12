using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Real-time and status-change notifications for parking lots, floors, slots, and staff assignments.
/// </summary>
public interface ILotStatusChangedNotifier
{
    Task NotifyAsync(LotStatusChange change, CancellationToken cancellationToken = default);

    Task NotifySlotStatusChangedAsync(ParkingSlotDto slot, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    Task NotifySlotsBatchUpdatedAsync(Guid lotId, Guid floorId, IReadOnlyList<ParkingSlotDto> slots, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    Task NotifyFloorStatusChangedAsync(Guid floorId, IReadOnlyList<ParkingSlotDto> changedSlots, int availableCount, int totalCount, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    Task NotifyFloorLayoutUpdatedAsync(Guid lotId, Guid floorId, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    Task NotifyStaffAssignmentChangedAsync(StaffAssignmentChangedNotice notice, bool broadcastToAll = true, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed record LotStatusChange(
    Guid LotId,
    ParkingLotStatus OldStatus,
    ParkingLotStatus NewStatus,
    bool WasActive,
    bool IsActive,
    string? Reason,
    Guid ChangedBy,
    DateTime ChangedAtUtc);

public sealed record StaffAssignmentChangedNotice(
    Guid StaffUserId,
    Guid ParkingLotId,
    string LotName,
    string LotCode,
    string? Note,
    DateTimeOffset EffectiveTime);
