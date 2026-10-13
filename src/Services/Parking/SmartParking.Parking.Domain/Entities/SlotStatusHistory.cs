using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Entities;

public class SlotStatusHistory
{
    public long Id { get; private set; }
    public Guid SlotId { get; private set; }
    public SlotStatus OldStatus { get; private set; }
    public SlotStatus NewStatus { get; private set; }
    public string? ChangedReason { get; private set; }
    public string? TriggeredBy { get; private set; }
    public string? PlateNumber { get; private set; }
    public DateTime ChangedAt { get; private set; } = DateTime.UtcNow;

    public ParkingSlot Slot { get; private set; } = null!;

    private SlotStatusHistory() { }

    public static SlotStatusHistory Create(
        Guid slotId,
        SlotStatus oldStatus,
        SlotStatus newStatus,
        string? changedReason = null,
        string? triggeredBy = null,
        string? plateNumber = null)
    {
        return new SlotStatusHistory
        {
            SlotId = slotId,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            ChangedReason = changedReason?.Trim(),
            TriggeredBy = triggeredBy?.Trim(),
            PlateNumber = plateNumber?.Trim(),
            ChangedAt = DateTime.UtcNow
        };
    }
}
