using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Domain.Interfaces;

/// <summary>
/// Repository contract for managing <see cref="CheckoutSyncTask"/> outbox records.
/// </summary>
public interface ICheckoutSyncTaskRepository
{
    /// <summary>
    /// Enqueues a new check-out synchronization task into the current unit-of-work transaction.
    /// </summary>
    /// <param name="task">Outbox task entity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous add operation.</returns>
    Task AddAsync(CheckoutSyncTask task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing check-out synchronization task.
    /// </summary>
    /// <param name="task">Outbox task entity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous update operation.</returns>
    Task UpdateAsync(CheckoutSyncTask task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a pending (incomplete) sync task that is due for retry on or before <paramref name="utcNow"/>.
    /// </summary>
    /// <param name="utcNow">Reference UTC timestamp.</param>
    /// <param name="limit">Maximum number of tasks to return per sweep.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of pending due tasks ordered oldest retry first.</returns>
    Task<IReadOnlyList<CheckoutSyncTask>> GetDueTasksAsync(DateTime utcNow, int limit = 25, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a check-out synchronization task by its session identifier.
    /// </summary>
    /// <param name="sessionId">Associated session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The task if found; otherwise <c>null</c>.</returns>
    Task<CheckoutSyncTask?> GetBySessionIdAsync(Guid sessionId, CancellationToken cancellationToken = default);
}
