using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// Summary of a user's loyalty points, tier status, and earn/redeem rates.
/// </summary>
public sealed record LoyaltySummaryDto(
    int AvailablePoints,
    int LifetimePoints,
    string Tier,
    string? NextTier,
    int NextTierTargetPoints,
    decimal TierMultiplier,
    decimal VndPerBasePoint,
    decimal RedeemVndPerPoint,
    int MinimumRedeemPoints)
{
    /// <summary>
    /// Creates a <see cref="LoyaltySummaryDto"/> from a <see cref="Wallet"/> entity.
    /// </summary>
    /// <param name="wallet">The wallet entity.</param>
    /// <returns>Mapped loyalty summary DTO.</returns>
    public static LoyaltySummaryDto FromWallet(Wallet wallet)
    {
        var tier = wallet.LoyaltyTier;
        var (nextTier, targetPoints) = LoyaltyPolicyCalculator.GetNextTierInfo(tier);
        return new LoyaltySummaryDto(
            wallet.LoyaltyPoints,
            wallet.LifetimeLoyaltyPoints,
            tier.ToString(),
            nextTier,
            targetPoints,
            LoyaltyPolicyCalculator.GetTierMultiplier(tier),
            LoyaltyPolicyCalculator.VndPerBasePoint,
            LoyaltyPolicyCalculator.RedeemVndPerPoint,
            LoyaltyPolicyCalculator.MinimumRedeemPoints);
    }
}

/// <summary>
/// DTO representing a single loyalty point ledger entry.
/// </summary>
public sealed record LoyaltyTransactionDto(
    Guid Id,
    string TransactionType,
    int PointsDelta,
    int BalanceAfter,
    int LifetimeBalanceAfter,
    decimal AmountVnd,
    string Description,
    string? ReferenceId,
    DateTime CreatedAt)
{
    /// <summary>
    /// Maps a <see cref="LoyaltyTransaction"/> entity to <see cref="LoyaltyTransactionDto"/>.
    /// </summary>
    /// <param name="entity">Loyalty transaction entity.</param>
    /// <returns>Mapped DTO.</returns>
    public static LoyaltyTransactionDto FromEntity(LoyaltyTransaction entity) =>
        new(
            entity.Id,
            entity.TransactionType.ToString(),
            entity.PointsDelta,
            entity.BalanceAfter,
            entity.LifetimeBalanceAfter,
            entity.AmountVnd,
            entity.Description,
            entity.ReferenceId,
            entity.CreatedAt);
}

/// <summary>
/// Paginated loyalty transaction history response.
/// </summary>
public sealed record PagedLoyaltyTransactionsDto(
    IReadOnlyList<LoyaltyTransactionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>
/// Result returned after redeeming loyalty points into the wallet balance.
/// </summary>
public sealed record RedeemLoyaltyPointsResponseDto(
    int RedeemedPoints,
    decimal AddedBonusVnd,
    int RemainingPoints,
    int LifetimePoints,
    string Tier,
    decimal NewWalletBalance);

/// <summary>
/// DTO representing a loyalty discount voucher owned by the customer.
/// </summary>
public sealed record LoyaltyVoucherDto(
    Guid Id,
    string Code,
    string Title,
    string Description,
    decimal DiscountAmount,
    decimal MinOrderAmount,
    int PointsCost,
    string Status,
    DateTime ExpiresAt,
    DateTime? UsedAt,
    DateTime CreatedAt)
{
    /// <summary>
    /// Maps a <see cref="LoyaltyVoucher"/> domain entity to <see cref="LoyaltyVoucherDto"/>.
    /// </summary>
    /// <param name="entity">Voucher entity.</param>
    /// <returns>Mapped DTO.</returns>
    public static LoyaltyVoucherDto FromEntity(LoyaltyVoucher entity) =>
        new(
            entity.Id,
            entity.Code,
            entity.Title,
            entity.Description,
            entity.DiscountAmount,
            entity.MinOrderAmount,
            entity.PointsCost,
            entity.GetEffectiveStatus().ToString().ToLowerInvariant(),
            entity.ExpiresAt,
            entity.UsedAt,
            entity.CreatedAt);
}

/// <summary>
/// Result returned after redeeming loyalty points for a parking discount voucher.
/// </summary>
public sealed record RedeemLoyaltyVoucherResponseDto(
    LoyaltyVoucherDto Voucher,
    int RedeemedPoints,
    int RemainingPoints,
    int LifetimePoints,
    string Tier);
