using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// EF Core repository implementation for <see cref="LoyaltyTransaction"/>.
/// </summary>
public class LoyaltyRepository : ILoyaltyRepository
{
    private readonly PaymentDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="LoyaltyRepository"/>.
    /// </summary>
    /// <param name="context">Payment database context.</param>
    public LoyaltyRepository(PaymentDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc/>
    public async Task<bool> ExistsByReferenceAsync(
        string referenceId,
        LoyaltyTransactionType transactionType,
        CancellationToken cancellationToken = default)
    {
        return await _context.LoyaltyTransactions
            .AnyAsync(x => x.ReferenceId == referenceId && x.TransactionType == transactionType, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddAsync(LoyaltyTransaction transaction, CancellationToken cancellationToken = default)
    {
        await _context.LoyaltyTransactions.AddAsync(transaction, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<LoyaltyTransaction> Items, int TotalCount)> GetPagedByUserIdAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.LoyaltyTransactions
            .Where(x => x.UserId == userId);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <inheritdoc/>
    public async Task AddVoucherAsync(LoyaltyVoucher voucher, CancellationToken cancellationToken = default)
    {
        await _context.LoyaltyVouchers.AddAsync(voucher, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LoyaltyVoucher>> GetVouchersByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _context.LoyaltyVouchers
            .AsNoTracking()
            .Where(v => v.UserId == userId)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<LoyaltyVoucher?> GetVoucherByCodeAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return await _context.LoyaltyVouchers
            .FirstOrDefaultAsync(v => v.UserId == userId && v.Code == normalized, cancellationToken);
    }

    /// <inheritdoc/>
    public void UpdateVoucher(LoyaltyVoucher voucher)
    {
        _context.LoyaltyVouchers.Update(voucher);
    }
}
