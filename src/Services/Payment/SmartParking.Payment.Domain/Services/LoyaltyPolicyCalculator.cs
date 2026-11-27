using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Services;

/// <summary>
/// Pure domain policy calculator for SPACEIN Loyalty Points:
/// 10,000 VND spent = 1 base point, multiplied by tier (1.0x / 1.2x / 1.5x / 2.0x);
/// 100 points redeem to 10,000 VND (1 point = 100 VND).
/// </summary>
public static class LoyaltyPolicyCalculator
{
    /// <summary>VND spending required to earn 1 base point.</summary>
    public const decimal VndPerBasePoint = 10_000m;

    /// <summary>VND value credited to wallet per redeemed point.</summary>
    public const decimal RedeemVndPerPoint = 100m;

    /// <summary>Minimum points required per redemption (and step multiple).</summary>
    public const int MinimumRedeemPoints = 100;

    /// <summary>
    /// Determines the loyalty tier from cumulative lifetime points.
    /// </summary>
    /// <param name="lifetimePoints">Cumulative lifetime points earned.</param>
    /// <returns>The corresponding <see cref="LoyaltyTier"/>.</returns>
    public static LoyaltyTier CalculateTier(int lifetimePoints) => lifetimePoints switch
    {
        >= 2000 => LoyaltyTier.Premium,
        >= 1000 => LoyaltyTier.Gold,
        >= 500 => LoyaltyTier.Silver,
        _ => LoyaltyTier.Standard
    };

    /// <summary>
    /// Returns the earn multiplier for a given loyalty tier.
    /// </summary>
    /// <param name="tier">Loyalty tier.</param>
    /// <returns>Multiplier (1.0, 1.2, 1.5, or 2.0).</returns>
    public static decimal GetTierMultiplier(LoyaltyTier tier) => tier switch
    {
        LoyaltyTier.Premium => 2.0m,
        LoyaltyTier.Gold => 1.5m,
        LoyaltyTier.Silver => 1.2m,
        _ => 1.0m
    };

    /// <summary>
    /// Returns the next loyalty tier and target lifetime points, or null when already at <see cref="LoyaltyTier.Premium"/>.
    /// </summary>
    /// <param name="tier">Current tier.</param>
    /// <returns>Tuple of next tier name and threshold, or (null, 2000) for Premium.</returns>
    public static (string? NextTier, int TargetPoints) GetNextTierInfo(LoyaltyTier tier) => tier switch
    {
        LoyaltyTier.Standard => (nameof(LoyaltyTier.Silver), 500),
        LoyaltyTier.Silver => (nameof(LoyaltyTier.Gold), 1000),
        LoyaltyTier.Gold => (nameof(LoyaltyTier.Premium), 2000),
        _ => (null, 2000)
    };

    /// <summary>
    /// Checks whether a payment type is eligible to earn loyalty points (parking consumption only; excludes top-ups/refunds).
    /// </summary>
    /// <param name="paymentType">Payment type.</param>
    /// <returns>True if eligible for earning points.</returns>
    public static bool IsEligiblePaymentType(PaymentType paymentType) =>
        paymentType is PaymentType.SessionFee
            or PaymentType.BookingDeposit
            or PaymentType.MonthlySubscription
            or PaymentType.DebtSettlement;

    /// <summary>
    /// Calculates points earned for a completed payment amount, tier, and payment type.
    /// </summary>
    /// <param name="amountVnd">Paid amount in VND.</param>
    /// <param name="tier">Customer's current loyalty tier.</param>
    /// <param name="paymentType">Category of the payment.</param>
    /// <returns>Integer points earned (0 if ineligible or below 10,000 VND).</returns>
    public static int CalculateEarnedPoints(decimal amountVnd, LoyaltyTier tier, PaymentType paymentType)
    {
        if (!IsEligiblePaymentType(paymentType) || amountVnd < VndPerBasePoint)
        {
            return 0;
        }

        var basePoints = Math.Floor(amountVnd / VndPerBasePoint);
        return (int)Math.Floor(basePoints * GetTierMultiplier(tier));
    }

    /// <summary>
    /// Represents a redeemable discount voucher tier in the SPACEIN loyalty catalog.
    /// </summary>
    /// <param name="TierKey">Canonical tier key (e.g., <c>VOUCHER_5K</c>).</param>
    /// <param name="CodePrefix">Prefix used when generating voucher codes (e.g., <c>SP5K</c>).</param>
    /// <param name="PointsCost">Points required to redeem this voucher.</param>
    /// <param name="DiscountAmountVnd">Fixed discount amount in VND.</param>
    /// <param name="MinOrderAmountVnd">Minimum booking subtotal in VND required to apply this voucher.</param>
    /// <param name="ValidityDays">Number of days from redemption until expiration.</param>
    /// <param name="Title">Display title in Vietnamese.</param>
    /// <param name="Description">Human-readable eligibility description in Vietnamese.</param>
    public sealed record LoyaltyVoucherPackage(
        string TierKey,
        string CodePrefix,
        int PointsCost,
        decimal DiscountAmountVnd,
        decimal MinOrderAmountVnd,
        int ValidityDays,
        string Title,
        string Description);

    /// <summary>
    /// Available voucher redemption tiers (5k, 10k, 20k VND).
    /// Ratio stays aligned at 10 points = 1,000 VND with progressive minimum order thresholds.
    /// </summary>
    public static readonly IReadOnlyList<LoyaltyVoucherPackage> VoucherCatalog =
    [
        new(
            TierKey: "VOUCHER_5K",
            CodePrefix: "SP5K",
            PointsCost: 50,
            DiscountAmountVnd: 5_000m,
            MinOrderAmountVnd: 15_000m,
            ValidityDays: 30,
            Title: "Voucher giảm 5.000 ₫",
            Description: "Áp dụng cho đơn đặt chỗ từ 15.000 ₫ tại tất cả bãi đỗ SPACEIN."),
        new(
            TierKey: "VOUCHER_10K",
            CodePrefix: "SP10K",
            PointsCost: 100,
            DiscountAmountVnd: 10_000m,
            MinOrderAmountVnd: 30_000m,
            ValidityDays: 30,
            Title: "Voucher giảm 10.000 ₫",
            Description: "Áp dụng cho đơn đặt chỗ từ 30.000 ₫ tại tất cả bãi đỗ SPACEIN."),
        new(
            TierKey: "VOUCHER_20K",
            CodePrefix: "SP20K",
            PointsCost: 200,
            DiscountAmountVnd: 20_000m,
            MinOrderAmountVnd: 50_000m,
            ValidityDays: 30,
            Title: "Voucher giảm 20.000 ₫",
            Description: "Áp dụng cho đơn đặt chỗ từ 50.000 ₫ tại tất cả bãi đỗ SPACEIN.")
    ];

    /// <summary>
    /// Resolves a voucher package from either its tier key (e.g., <c>VOUCHER_10K</c>) or its VND discount value.
    /// </summary>
    /// <param name="voucherAmountVnd">Optional VND discount value (5000, 10000, or 20000).</param>
    /// <param name="tierKey">Optional canonical tier key.</param>
    /// <returns>The matching <see cref="LoyaltyVoucherPackage"/>, or <c>null</c> if invalid.</returns>
    public static LoyaltyVoucherPackage? ResolveVoucherPackage(decimal? voucherAmountVnd, string? tierKey = null)
    {
        if (!string.IsNullOrWhiteSpace(tierKey))
        {
            var byKey = VoucherCatalog.FirstOrDefault(p =>
                string.Equals(p.TierKey, tierKey.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byKey != null)
            {
                return byKey;
            }
        }

        if (voucherAmountVnd.HasValue)
        {
            return VoucherCatalog.FirstOrDefault(p => p.DiscountAmountVnd == voucherAmountVnd.Value);
        }

        return null;
    }

    /// <summary>
    /// Calculates the VND wallet credit for redeeming <paramref name="points"/>.
    /// </summary>
    /// <param name="points">Points to redeem (must be >= 100 and a multiple of 100).</param>
    /// <returns>VND amount to credit to the wallet.</returns>
    public static decimal CalculateRedeemAmountVnd(int points)
    {
        if (points < MinimumRedeemPoints || points % MinimumRedeemPoints != 0)
        {
            throw new ArgumentException($"Số điểm quy đổi phải tối thiểu {MinimumRedeemPoints} và là bội số của {MinimumRedeemPoints}.", nameof(points));
        }

        return points * RedeemVndPerPoint;
    }
}
