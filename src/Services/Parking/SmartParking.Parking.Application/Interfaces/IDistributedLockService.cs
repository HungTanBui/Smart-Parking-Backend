namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Provides a distributed lock mechanism to synchronize concurrent operations across multiple processes/nodes.
/// </summary>
public interface IDistributedLockService
{
    /// <summary>
    /// Attempts to acquire an exclusive distributed lock for the specified resource key.
    /// </summary>
    /// <param name="key">The unique resource identifier to lock (e.g., lock:slot:{slotId}).</param>
    /// <param name="expiry">The time-to-live for the lock to automatically expire if not explicitly released.</param>
    /// <returns>
    /// An <see cref="IAsyncDisposable"/> instance representing the acquired lock that releases it upon disposal,
    /// or <c>null</c> if the lock could not be acquired because another process already holds it.
    /// </returns>
    Task<IAsyncDisposable?> TryAcquireLockAsync(string key, TimeSpan? expiry = null);
}

