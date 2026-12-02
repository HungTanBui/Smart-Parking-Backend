using System.Collections.Concurrent;
using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions;

/// <summary>
/// In-process per-lot <see cref="SemaphoreSlim"/> fallback implementation of <see cref="ISubscriptionQuotaLock"/>
/// used when no database-level lock implementation is supplied (e.g., in unit tests).
/// </summary>
public sealed class InMemorySubscriptionQuotaLock : ISubscriptionQuotaLock
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _lotLocks = new();

    /// <inheritdoc/>
    public async Task<T> ExecuteWithLotLockAsync<T>(
        Guid parkingLotId,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        var semaphore = _lotLocks.GetOrAdd(parkingLotId, static _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(cancellationToken);
        try
        {
            return await action(cancellationToken);
        }
        finally
        {
            semaphore.Release();
        }
    }
}
