namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Serializes critical sections that check and mutate lot-level monthly subscription quota
/// to prevent concurrent requests from exceeding the capacity threshold.
/// </summary>
public interface ISubscriptionQuotaLock
{
    /// <summary>
    /// Executes <paramref name="action"/> exclusively for <paramref name="parkingLotId"/>
    /// (within a database transaction / application lock when backed by SQL Server).
    /// </summary>
    /// <typeparam name="T">Return type of the critical section.</typeparam>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="action">Asynchronous operation to run while holding the lot lock.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value returned by <paramref name="action"/>.</returns>
    Task<T> ExecuteWithLotLockAsync<T>(
        Guid parkingLotId,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);
}
