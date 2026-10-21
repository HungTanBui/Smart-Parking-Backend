using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Called after a lot's status or active flag changes. The current implementation does nothing.
/// TODO (Booking/Session task, OR-LOT-04): when a lot becomes Closed/Maintenance or is deactivated,
/// block new check-ins and bookings, notify users with upcoming bookings and refund them.
/// </summary>
public interface ILotStatusChangedNotifier
{
    Task NotifyAsync(LotStatusChange change, CancellationToken cancellationToken = default);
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
