using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Ledger entry recording a loyalty point change (earn, redeem, or clawback).
/// </summary>
public class LoyaltyTransaction
{
    /// <summary>Unique identifier of the loyalty transaction.</summary>
    public Guid Id { get; private set; }

    /// <summary>Associated wallet identifier.</summary>
    public Guid WalletId { get; private set; }

    /// <summary>Owner user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Type of point movement (Earn, Redeem, Clawback).</summary>
    public LoyaltyTransactionType TransactionType { get; private set; }

    /// <summary>Signed point delta (positive for Earn, negative for Redeem/Clawback).</summary>
    public int PointsDelta { get; private set; }

    /// <summary>Available redeemable points after this transaction.</summary>
    public int BalanceAfter { get; private set; }

    /// <summary>Cumulative lifetime points after this transaction.</summary>
    public int LifetimeBalanceAfter { get; private set; }

    /// <summary>Associated VND amount (spending amount for Earn, or wallet credit for Redeem).</summary>
    public decimal AmountVnd { get; private set; }

    /// <summary>Human-readable description in Vietnamese.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Idempotency reference ID (e.g., PaymentTransaction.Id).</summary>
    public string? ReferenceId { get; private set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>Parent wallet navigation.</summary>
    public Wallet Wallet { get; private set; } = null!;

    private LoyaltyTransaction() { }

    /// <summary>
    /// Creates a new <see cref="LoyaltyTransaction"/> ledger entry.
    /// </summary>
    /// <param name="walletId">Wallet ID.</param>
    /// <param name="userId">User ID.</param>
    /// <param name="transactionType">Earn, Redeem, or Clawback.</param>
    /// <param name="pointsDelta">Signed point delta.</param>
    /// <param name="balanceAfter">Available points after.</param>
    /// <param name="lifetimeBalanceAfter">Lifetime points after.</param>
    /// <param name="amountVnd">Associated VND amount.</param>
    /// <param name="description">Description text.</param>
    /// <param name="referenceId">Optional reference ID.</param>
    /// <returns>The created <see cref="LoyaltyTransaction"/>.</returns>
    public static LoyaltyTransaction Create(
        Guid walletId,
        Guid userId,
        LoyaltyTransactionType transactionType,
        int pointsDelta,
        int balanceAfter,
        int lifetimeBalanceAfter,
        decimal amountVnd,
        string description,
        string? referenceId = null)
    {
        return new LoyaltyTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = transactionType,
            PointsDelta = pointsDelta,
            BalanceAfter = balanceAfter,
            LifetimeBalanceAfter = lifetimeBalanceAfter,
            AmountVnd = amountVnd,
            Description = description,
            ReferenceId = referenceId,
            CreatedAt = DateTime.UtcNow
        };
    }
}
