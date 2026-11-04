using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Implements the Unit of Work pattern using EF Core's ParkingDbContext, handling unique constraint and optimistic concurrency conflicts.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    // SQL Server: duplicate key in a unique index (2601) or unique constraint (2627)
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    private readonly ParkingDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfWork"/> class.
    /// </summary>
    /// <param name="context">The database context for persistence operations.</param>
    public UnitOfWork(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Persists all tracked changes to the database within a transactional boundary.
    /// Translates SQL unique index violations and optimistic concurrency conflicts into typed application exceptions.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of state entries written to the database.</returns>
    /// <exception cref="UniqueConstraintViolationException">Thrown when a database unique constraint or unique index is violated.</exception>
    /// <exception cref="ConcurrencyException">Thrown when an optimistic concurrency token mismatch occurs.</exception>
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException("Ô đỗ vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            throw new UniqueConstraintViolationException(ex);
        }
    }
}
