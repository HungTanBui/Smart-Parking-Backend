using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

public class UnitOfWork : IUnitOfWork
{
    // SQL Server: duplicate key in a unique index (2601) or unique constraint (2627)
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    private readonly ParkingDbContext _context;

    public UnitOfWork(ParkingDbContext context)
    {
        _context = context;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            throw new UniqueConstraintViolationException(ex);
        }
    }
}
