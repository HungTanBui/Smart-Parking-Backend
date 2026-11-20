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
}
