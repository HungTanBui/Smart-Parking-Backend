using SmartParking.Session.Domain.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Application.Common.Exceptions;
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
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql &&
            sql.Message.Contains("IX_ParkingSessions_Active_Lot_Slot", StringComparison.Ordinal))
        {
            throw new SlotOccupiedException();
        }
    }
}
