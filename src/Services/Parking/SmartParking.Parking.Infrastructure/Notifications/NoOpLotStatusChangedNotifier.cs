using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Notifications;

/// <summary>
/// Placeholder until Booking/Session exist: only logs the change.
/// The Booking task replaces it to block check-ins/bookings and notify/refund affected users (OR-LOT-04).
/// </summary>
public class NoOpLotStatusChangedNotifier : ILotStatusChangedNotifier
{
    private readonly ILogger<NoOpLotStatusChangedNotifier> _logger;

    public NoOpLotStatusChangedNotifier(ILogger<NoOpLotStatusChangedNotifier> logger)
    {
        _logger = logger;
    }

    public Task NotifyAsync(LotStatusChange change, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "Parking lot {LotId} changed: status {OldStatus} -> {NewStatus}, active {WasActive} -> {IsActive} by {AdminId}.",
            change.LotId, change.OldStatus, change.NewStatus, change.WasActive, change.IsActive, change.ChangedBy);
        return Task.CompletedTask;
    }
}
