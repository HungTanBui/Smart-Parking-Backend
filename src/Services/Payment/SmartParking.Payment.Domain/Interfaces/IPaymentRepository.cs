using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Interfaces;

/// <summary>
/// Repository interface for managing PaymentTransaction entities.
/// </summary>
public interface IPaymentRepository
{
    /// <summary>
    /// Gets a payment transaction by its primary key ID.
    /// </summary>
    /// <param name="id">The transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction if found, otherwise null.</returns>
    Task<PaymentTransaction?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a payment transaction by its unique external reference (vnp_TxnRef).
    /// </summary>
    /// <param name="transactionReference">Gateway reference code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction if found, otherwise null.</returns>
    Task<PaymentTransaction?> GetByReferenceAsync(string transactionReference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the most recent payment transaction associated with a business entity reference (e.g., SessionId).
    /// </summary>
    /// <param name="orderReferenceId">The business reference ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction if found, otherwise null.</returns>
    Task<PaymentTransaction?> GetByOrderReferenceIdAsync(string orderReferenceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the most recent payment transaction associated with an order reference and payment type.
    /// </summary>
    /// <param name="orderReferenceId">The business reference ID (e.g. SessionId).</param>
    /// <param name="paymentType">The payment category (e.g. DebtSettlement).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction if found, otherwise null.</returns>
    Task<PaymentTransaction?> GetLatestByOrderReferenceIdAndTypeAsync(
        string orderReferenceId,
        PaymentType paymentType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets completed transactions of one type for an order reference, oldest payment first.
    /// </summary>
    Task<IReadOnlyList<PaymentTransaction>> GetCompletedByOrderReferenceIdAsync(
        string orderReferenceId,
        PaymentType paymentType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets pending gateway or payment transactions (excluding counter cash refunds) for an order reference, oldest first.
    /// </summary>
    /// <param name="orderReferenceId">The business reference ID (e.g., Reservation ID).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Pending transactions ordered by creation timestamp ascending.</returns>
    Task<IReadOnlyList<PaymentTransaction>> GetPendingByOrderReferenceIdAsync(
        string orderReferenceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the pending cash refunds of one lot, oldest first.
    /// </summary>
    Task<IReadOnlyList<PaymentTransaction>> GetPendingCashRefundsByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically moves a pending cash refund to Completed; false when someone else already paid it out.
    /// </summary>
    Task<bool> TryClaimCashRefundAsync(Guid cashRefundId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all transactions in Pending status that were created prior to cutoffUtc.
    /// </summary>
    /// <param name="cutoffUtc">Cutoff timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of expired pending transactions.</returns>
    Task<IReadOnlyList<PaymentTransaction>> GetExpiredPendingTransactionsAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets paginated payment transactions for a specific user.
    /// </summary>
    /// <param name="userId">The user GUID.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="page">1-based page index.</param>
    /// <param name="pageSize">Number of items per page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A tuple of items and total count.</returns>
    Task<(IReadOnlyList<PaymentTransaction> Items, int TotalCount)> GetByUserIdPagedAsync(
        Guid userId,
        PaymentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new payment transaction to tracking.
    /// </summary>
    /// <param name="transaction">The transaction entity to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(PaymentTransaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing payment transaction.
    /// </summary>
    /// <param name="transaction">The transaction entity to update.</param>
    void Update(PaymentTransaction transaction);

    /// <summary>
    /// Gets completed transactions awaiting booking confirmation reconciliation, oldest first.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transactions needing Booking confirmation/refund reconciliation.</returns>
    Task<IReadOnlyList<PaymentTransaction>> GetTransactionsNeedingBookingReconciliationAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds completed or existing payment transactions belonging to a user matching any reference in <paramref name="references"/>
    /// against either <c>TransactionReference</c> or <c>OrderReferenceId</c>.
    /// </summary>
    /// <param name="userId">Owner user ID.</param>
    /// <param name="references">Reference strings to match.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching payment transactions ordered newest first.</returns>
    Task<IReadOnlyList<PaymentTransaction>> GetByUserIdAndReferencesAsync(
        Guid userId,
        IReadOnlyCollection<string> references,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets completed revenue transactions matching a parking lot ID or any of its order references.
    /// </summary>
    /// <param name="lotId">Target parking lot ID.</param>
    /// <param name="orderReferenceIds">Known reservation, subscription, order, or session reference IDs owned by the lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completed revenue transactions ordered newest first.</returns>
    Task<IReadOnlyList<PaymentTransaction>> GetCompletedRevenuePaymentsForLotAsync(
        Guid lotId,
        IReadOnlyCollection<string> orderReferenceIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets total settled cash refund amounts grouped by original transaction reference.
    /// </summary>
    /// <param name="transactionReferences">Original payment transaction references.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary mapping original transaction reference to total settled cash refund amount.</returns>
    Task<IReadOnlyDictionary<string, long>> GetRefundedAmountsByTransactionReferencesAsync(
        IReadOnlyCollection<string> transactionReferences,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the subset of <paramref name="orderReferenceIds"/> that have at least one completed
    /// <see cref="PaymentType.SessionFee"/> or <see cref="PaymentType.DebtSettlement"/> payment.
    /// </summary>
    /// <param name="orderReferenceIds">Candidate session or order reference identifiers.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Case-insensitive set of already-paid order reference identifiers.</returns>
    Task<HashSet<string>> GetPaidOrderReferenceIdsAsync(
        IReadOnlyCollection<string> orderReferenceIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets expired <see cref="PaymentType.DebtSettlement"/> transactions with an owner user and order reference
    /// recorded since <paramref name="sinceUtc"/>.
    /// </summary>
    /// <param name="sinceUtc">Inclusive UTC lower boundary.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of expired debt settlement transactions.</returns>
    Task<IReadOnlyList<PaymentTransaction>> GetExpiredDebtTransactionsAsync(
        DateTime sinceUtc,
        CancellationToken cancellationToken = default);
}
