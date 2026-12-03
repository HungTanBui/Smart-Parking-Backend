using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Repository implementation for PaymentTransaction entities using Entity Framework Core.
/// </summary>
public class PaymentRepository : IPaymentRepository
{
    private readonly PaymentDbContext _context;

    /// <summary>
    /// Initializes a new instance of PaymentRepository.
    /// </summary>
    /// <param name="context">The database context.</param>
    public PaymentRepository(PaymentDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Gets a payment transaction by primary key ID.
    /// </summary>
    /// <param name="id">Transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction entity or null.</returns>
    public async Task<PaymentTransaction?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>
    /// Gets a payment transaction by unique transaction reference.
    /// </summary>
    /// <param name="transactionReference">Gateway reference code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction entity or null.</returns>
    public async Task<PaymentTransaction?> GetByReferenceAsync(string transactionReference, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .FirstOrDefaultAsync(x => x.TransactionReference == transactionReference, cancellationToken);
    }

    /// <summary>
    /// Gets the most recent payment transaction for an order reference ID.
    /// </summary>
    /// <param name="orderReferenceId">Business reference ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction entity or null.</returns>
    public async Task<PaymentTransaction?> GetByOrderReferenceIdAsync(string orderReferenceId, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(x => x.OrderReferenceId == orderReferenceId)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Gets the most recent payment transaction associated with an order reference and payment type.
    /// </summary>
    /// <param name="orderReferenceId">The business reference ID (e.g. SessionId).</param>
    /// <param name="paymentType">The payment category (e.g. DebtSettlement).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction if found, otherwise null.</returns>
    public async Task<PaymentTransaction?> GetLatestByOrderReferenceIdAndTypeAsync(
        string orderReferenceId,
        PaymentType paymentType,
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(x => x.OrderReferenceId == orderReferenceId && x.PaymentType == paymentType)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PaymentTransaction>> GetCompletedByOrderReferenceIdAsync(
        string orderReferenceId,
        PaymentType paymentType,
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(x => x.OrderReferenceId == orderReferenceId
                && x.PaymentType == paymentType
                && x.Status == PaymentStatus.Completed)
            .OrderBy(x => x.PayDate ?? x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PaymentTransaction>> GetPendingByOrderReferenceIdAsync(
        string orderReferenceId,
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(x => x.OrderReferenceId == orderReferenceId
                && x.Status == PaymentStatus.Pending
                && x.PaymentType != PaymentType.CashRefund)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PaymentTransaction>> GetPendingCashRefundsByLotAsync(
        Guid lotId,
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .AsNoTracking()
            .Where(x => x.PaymentType == PaymentType.CashRefund && x.Status == PaymentStatus.Pending && x.LotId == lotId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> TryClaimCashRefundAsync(Guid cashRefundId, CancellationToken cancellationToken = default)
    {
        // A conditional UPDATE is the lock: only one caller sees a row change, so cash is handed out once.
        var rows = await _context.PaymentTransactions
            .Where(x => x.Id == cashRefundId && x.PaymentType == PaymentType.CashRefund && x.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, PaymentStatus.Completed), cancellationToken);
        return rows == 1;
    }

    /// <summary>
    /// Gets all transactions in Pending status that were created prior to cutoffUtc.
    /// </summary>
    /// <param name="cutoffUtc">Cutoff timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of expired pending transactions.</returns>
    public async Task<IReadOnlyList<PaymentTransaction>> GetExpiredPendingTransactionsAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            // A pending cash refund waits for staff, not for a gateway, so it never times out.
            .Where(x => x.Status == PaymentStatus.Pending && x.PaymentType != PaymentType.CashRefund && x.CreatedAt <= cutoffUtc)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Gets paginated payment transactions for a user.
    /// </summary>
    /// <param name="userId">User GUID.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="page">Page number.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated items and total count.</returns>
    public async Task<(IReadOnlyList<PaymentTransaction> Items, int TotalCount)> GetByUserIdPagedAsync(
        Guid userId,
        PaymentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        // Cash refunds are paid out at the counter; they are not payments the driver made.
        var query = _context.PaymentTransactions.AsNoTracking()
            .Where(x => x.UserId == userId && x.PaymentType != PaymentType.CashRefund);

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <summary>
    /// Adds a new payment transaction.
    /// </summary>
    /// <param name="transaction">Entity to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task AddAsync(PaymentTransaction transaction, CancellationToken cancellationToken = default)
    {
        await _context.PaymentTransactions.AddAsync(transaction, cancellationToken);
    }

    /// <summary>
    /// Updates an existing payment transaction.
    /// </summary>
    /// <param name="transaction">Entity to update.</param>
    public void Update(PaymentTransaction transaction)
    {
        _context.PaymentTransactions.Update(transaction);
    }

    /// <summary>
    /// Gets completed transactions awaiting durable booking confirmation reconciliation, oldest first.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transactions marked with <see cref="PaymentTransaction.NeedsBookingReconciliation"/>.</returns>
    public async Task<IReadOnlyList<PaymentTransaction>> GetTransactionsNeedingBookingReconciliationAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(x => x.NeedsBookingReconciliation && x.Status == PaymentStatus.Completed)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Finds payment transactions belonging to a user matching any reference in <paramref name="references"/>
    /// against either <c>TransactionReference</c> or <c>OrderReferenceId</c>.
    /// </summary>
    /// <param name="userId">Owner user ID.</param>
    /// <param name="references">Reference strings to match.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching payment transactions ordered newest first.</returns>
    public async Task<IReadOnlyList<PaymentTransaction>> GetByUserIdAndReferencesAsync(
        Guid userId,
        IReadOnlyCollection<string> references,
        CancellationToken cancellationToken = default)
    {
        if (references.Count == 0)
        {
            return Array.Empty<PaymentTransaction>();
        }

        return await _context.PaymentTransactions
            .AsNoTracking()
            .Where(x => x.UserId == userId
                && (references.Contains(x.TransactionReference)
                    || (x.OrderReferenceId != null && references.Contains(x.OrderReferenceId))))
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PaymentTransaction>> GetCompletedRevenuePaymentsForLotAsync(
        Guid lotId,
        IReadOnlyCollection<string> orderReferenceIds,
        CancellationToken cancellationToken = default)
    {
        var byId = new Dictionary<Guid, PaymentTransaction>();

        var directLotPayments = await _context.PaymentTransactions
            .AsNoTracking()
            .Where(x => x.Status == PaymentStatus.Completed
                && x.PaymentType != PaymentType.WalletTopup
                && x.PaymentType != PaymentType.CashRefund
                && x.LotId == lotId)
            .ToListAsync(cancellationToken);

        foreach (var tx in directLotPayments)
        {
            byId[tx.Id] = tx;
        }

        var distinctRefs = orderReferenceIds
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var chunk in distinctRefs.Chunk(500))
        {
            var matched = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(x => x.Status == PaymentStatus.Completed
                    && x.PaymentType != PaymentType.WalletTopup
                    && x.PaymentType != PaymentType.CashRefund
                    && x.OrderReferenceId != null
                    && chunk.Contains(x.OrderReferenceId))
                .ToListAsync(cancellationToken);

            foreach (var tx in matched)
            {
                byId[tx.Id] = tx;
            }
        }

        return byId.Values
            .OrderByDescending(x => x.PayDate ?? x.CreatedAt)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, long>> GetRefundedAmountsByTransactionReferencesAsync(
        IReadOnlyCollection<string> transactionReferences,
        CancellationToken cancellationToken = default)
    {
        var prefixed = transactionReferences
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(r => PaymentTransaction.CashRefundReferencePrefix + r)
            .ToList();

        if (prefixed.Count == 0)
        {
            return new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        }

        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in prefixed.Chunk(500))
        {
            var rows = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(x => x.PaymentType == PaymentType.CashRefund
                    && x.Status == PaymentStatus.Completed
                    && chunk.Contains(x.TransactionReference))
                .Select(x => new { x.TransactionReference, x.Amount })
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                if (!row.TransactionReference.StartsWith(PaymentTransaction.CashRefundReferencePrefix, StringComparison.Ordinal))
                    continue;

                var originalRef = row.TransactionReference[PaymentTransaction.CashRefundReferencePrefix.Length..];
                var rounded = (long)Math.Round(row.Amount, 0, MidpointRounding.AwayFromZero);
                result[originalRef] = result.GetValueOrDefault(originalRef) + rounded;
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<HashSet<string>> GetPaidOrderReferenceIdsAsync(
        IReadOnlyCollection<string> orderReferenceIds,
        CancellationToken cancellationToken = default)
    {
        var distinctRefs = orderReferenceIds
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var paid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (distinctRefs.Count == 0)
        {
            return paid;
        }

        foreach (var chunk in distinctRefs.Chunk(500))
        {
            var matched = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(x => (x.PaymentType == PaymentType.SessionFee || x.PaymentType == PaymentType.DebtSettlement)
                    && (x.Status == PaymentStatus.Completed || x.Status == PaymentStatus.Success)
                    && x.OrderReferenceId != null
                    && chunk.Contains(x.OrderReferenceId))
                .Select(x => x.OrderReferenceId!)
                .Distinct()
                .ToListAsync(cancellationToken);

            foreach (var orderRef in matched)
            {
                paid.Add(orderRef);
            }
        }

        return paid;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PaymentTransaction>> GetExpiredDebtTransactionsAsync(
        DateTime sinceUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .AsNoTracking()
            .Where(x => x.PaymentType == PaymentType.DebtSettlement
                && x.Status == PaymentStatus.Expired
                && x.UserId != null
                && x.OrderReferenceId != null
                && (x.ExpiredAtUtc ?? x.CreatedAt) >= sinceUtc)
            .OrderBy(x => x.ExpiredAtUtc ?? x.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
