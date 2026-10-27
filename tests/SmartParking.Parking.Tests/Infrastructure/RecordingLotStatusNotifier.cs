using System.Collections.Concurrent;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>Records the status changes the handlers report, so tests can check the hook is called.</summary>
public class RecordingLotStatusNotifier : ILotStatusChangedNotifier
{
    public ConcurrentQueue<LotStatusChange> Changes { get; } = new();

    public Task NotifyAsync(LotStatusChange change, CancellationToken cancellationToken = default)
    {
        Changes.Enqueue(change);
        return Task.CompletedTask;
    }
}
