using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Persistence.Repositories;

/// <summary>
/// Coordinates work across repositories and commits database changes within a transaction.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly SessionDbContext _context;

    public UnitOfWork(SessionDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Commits all pending entity changes to the database within a transaction.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The number of state entries written to the database.</returns>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _context.SaveChangesAsync(cancellationToken);
}
