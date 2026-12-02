using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Unit of work implementation coordinating database state persistence.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly PaymentDbContext _context;

    /// <summary>
    /// Initializes a new instance of UnitOfWork.
    /// </summary>
    /// <param name="context">The database context.</param>
    public UnitOfWork(PaymentDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Persists tracked entity changes to the database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of affected rows.</returns>
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is LoyaltyVoucher))
        {
            throw new BadRequestException("Voucher này đã được sử dụng.", "VOUCHER_ALREADY_USED");
        }
    }
}

