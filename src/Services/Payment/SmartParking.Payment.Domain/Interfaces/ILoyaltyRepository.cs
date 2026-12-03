using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Interfaces;

/// <summary>
/// Repository contract for querying and persisting <see cref="LoyaltyTransaction"/> ledger entries.
/// </summary>
public interface ILoyaltyRepository
{
    /// <summary>
    /// Checks whether a loyalty transaction already exists for the given reference and type (idempotency guard).
    /// </summary>
    /// <param name="referenceId">External reference ID (e.g., PaymentTransaction.Id).</param>
    /// <param name="transactionType">Transaction type.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if already recorded.</returns>
    Task<bool> ExistsByReferenceAsync(
        string referenceId,
        LoyaltyTransactionType transactionType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new loyalty transaction entry.
    /// </summary>
    /// <param name="transaction">The loyalty transaction entity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(LoyaltyTransaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves paginated loyalty point transactions for a user, newest first.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tuple of items and total count.</returns>
    Task<(IReadOnlyList<LoyaltyTransaction> Items, int TotalCount)> GetPagedByUserIdAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a newly redeemed loyalty voucher to persistence.
    /// </summary>
    /// <param name="voucher">The voucher entity to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddVoucherAsync(LoyaltyVoucher voucher, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all redeemed loyalty vouchers owned by a user, newest first.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="LoyaltyVoucher"/> entities.</returns>
    Task<IReadOnlyList<LoyaltyVoucher>> GetVouchersByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a redeemed voucher by user and code.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="code">Voucher code (case-insensitive).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching voucher if found; otherwise <c>null</c>.</returns>
    Task<LoyaltyVoucher?> GetVoucherByCodeAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a loyalty voucher entity as modified in persistence.
    /// </summary>
    /// <param name="voucher">The modified voucher entity.</param>
    void UpdateVoucher(LoyaltyVoucher voucher);
}
