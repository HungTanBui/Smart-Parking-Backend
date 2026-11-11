using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Persistence.Repositories;

/// <summary>
/// Implements the Unit of Work pattern using EF Core's BookingDbContext, handling unique constraint and optimistic concurrency conflicts.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private static readonly int[] UniqueViolationErrors = [2601, 2627];
    private readonly BookingDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="UnitOfWork"/>.
    /// </summary>
    /// <param name="context">The database context.</param>
    public UnitOfWork(BookingDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Persists all tracked changes to the database within a transactional boundary.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of state entries written to the database.</returns>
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
