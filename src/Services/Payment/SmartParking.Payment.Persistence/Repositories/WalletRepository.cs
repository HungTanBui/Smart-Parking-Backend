using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Repository implementation for Wallet and WalletTransaction entities using Entity Framework Core.
/// </summary>
public class WalletRepository : IWalletRepository
{
    private readonly PaymentDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="WalletRepository"/>.
    /// </summary>
    /// <param name="context">Payment database context.</param>
    public WalletRepository(PaymentDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Retrieves a user's wallet, checking uncommitted local context entities first to avoid duplicate inserts.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching <see cref="Wallet"/> if found; otherwise <c>null</c>.</returns>
    public async Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return _context.Wallets.Local.FirstOrDefault(w => w.UserId == userId)
            ?? await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Wallet?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Wallets
            .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddAsync(Wallet wallet, CancellationToken cancellationToken = default)
    {
        await _context.Wallets.AddAsync(wallet, cancellationToken);
    }

    /// <summary>
    /// Updates an existing tracked or detached wallet without overwriting newly added entities.
    /// </summary>
    /// <param name="wallet">Wallet entity to update.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task UpdateAsync(Wallet wallet, CancellationToken cancellationToken = default)
    {
        if (_context.Entry(wallet).State != EntityState.Added)
        {
            _context.Wallets.Update(wallet);
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task AddTransactionAsync(WalletTransaction transaction, CancellationToken cancellationToken = default)
    {
        await _context.WalletTransactions.AddAsync(transaction, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WalletTransaction>> GetTransactionsByWalletIdAsync(
        Guid walletId,
        int page,
        int pageSize,
        WalletTransactionType? type = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.WalletTransactions
            .AsNoTracking()
            .Where(t => t.WalletId == walletId);

        if (type.HasValue)
        {
            query = query.Where(t => t.TransactionType == type.Value);
        }

        return await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> CountTransactionsByWalletIdAsync(
        Guid walletId,
        WalletTransactionType? type = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.WalletTransactions
            .Where(t => t.WalletId == walletId);

        if (type.HasValue)
        {
            query = query.Where(t => t.TransactionType == type.Value);
        }

        return await query.CountAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<WalletTransaction?> GetTransactionByIdAsync(Guid transactionId, CancellationToken cancellationToken = default)
    {
        return await _context.WalletTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<decimal> GetDailySpentAmountAsync(Guid walletId, DateTime fromUtc, CancellationToken cancellationToken = default)
    {
        return await _context.WalletTransactions
            .Where(t => t.WalletId == walletId &&
                        t.CreatedAt >= fromUtc &&
                        t.Status == WalletTransactionStatus.Completed &&
                        (t.TransactionType == WalletTransactionType.Payment || t.TransactionType == WalletTransactionType.TransferOut))
            .SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;
    }

    /// <inheritdoc/>
    public async Task<bool> HasTopupForReferenceAsync(Guid walletId, string referenceId, CancellationToken cancellationToken = default)
    {
        return await _context.WalletTransactions
            .AsNoTracking()
            .AnyAsync(t => t.WalletId == walletId &&
                           t.TransactionType == WalletTransactionType.Topup &&
                           t.ReferenceId == referenceId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> HasRefundForReferenceAsync(Guid walletId, string referenceId, CancellationToken cancellationToken = default)
    {
        return await _context.WalletTransactions
            .AsNoTracking()
            .AnyAsync(t => t.WalletId == walletId &&
                           t.TransactionType == WalletTransactionType.Refund &&
                           t.ReferenceId == referenceId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, long>> GetRefundedAmountsByReferencesAsync(
        IReadOnlyCollection<string> referenceIds,
        CancellationToken cancellationToken = default)
    {
        var refs = referenceIds
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (refs.Count == 0)
        {
            return new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        }

        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in refs.Chunk(500))
        {
            var rows = await _context.WalletTransactions
                .AsNoTracking()
                .Where(t => t.TransactionType == WalletTransactionType.Refund
                    && t.Status == WalletTransactionStatus.Completed
                    && t.ReferenceId != null
                    && chunk.Contains(t.ReferenceId))
                .Select(t => new { ReferenceId = t.ReferenceId!, t.Amount })
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                var rounded = (long)Math.Round(row.Amount, 0, MidpointRounding.AwayFromZero);
                result[row.ReferenceId] = result.GetValueOrDefault(row.ReferenceId) + rounded;
            }
        }

        return result;
    }
}

