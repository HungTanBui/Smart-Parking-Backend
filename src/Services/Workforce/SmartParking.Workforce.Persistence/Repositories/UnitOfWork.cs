using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

/// <summary>
/// Saves the Workforce changes and turns database conflicts into the team's error types.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private static readonly int[] UniqueViolationErrors = [2601, 2627];
    private readonly WorkforceDbContext _context;

    /// <summary>
    /// Creates the unit of work.
    /// </summary>
    /// <param name="context">The Workforce database context.</param>
    public UnitOfWork(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Saves all pending changes.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ConcurrencyException">Another request changed the same row first.</exception>
    /// <exception cref="UniqueConstraintViolationException">A unique index was violated.</exception>
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            throw new UniqueConstraintViolationException(ex);
        }
    }
}
