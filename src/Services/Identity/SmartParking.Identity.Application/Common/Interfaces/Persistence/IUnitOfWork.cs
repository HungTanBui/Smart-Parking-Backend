using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Common.Interfaces.Persistence;

/// <summary>
/// Unit of Work interface coordinating database transactions and repository operations,
/// providing transaction boundary control similar to Spring Boot's transaction management.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Gets the repository managing user entity operations.
    /// </summary>
    IUserRepository UserRepository { get; }

    /// <summary>
    /// Gets the repository managing role entity operations.
    /// </summary>
    IRoleRepository RoleRepository { get; }

    /// <summary>
    /// Saves all changes made in this unit of work to the underlying database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The number of state entries written to the database.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Begins a database transaction if one is not already active.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the begin transaction operation.</returns>
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves all tracked changes and commits the current transaction.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the commit transaction operation.</returns>
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the active transaction, discarding any uncommitted changes from the database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the rollback transaction operation.</returns>
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a value indicating whether a transaction is currently open on the underlying database context.
    /// </summary>
    bool HasActiveTransaction { get; }
}
