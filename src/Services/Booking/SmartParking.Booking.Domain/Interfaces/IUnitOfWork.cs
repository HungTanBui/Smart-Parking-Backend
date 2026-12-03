namespace SmartParking.Booking.Domain.Interfaces;

/// <summary>
/// Defines the Unit of Work contract for coordinating database transactions in the Booking domain.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Persists all pending changes within the current transaction boundary to the database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of state entries written to the database.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
