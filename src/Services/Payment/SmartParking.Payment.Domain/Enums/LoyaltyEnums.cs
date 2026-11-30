namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Customer loyalty membership tiers based on cumulative lifetime loyalty points.
/// </summary>
public enum LoyaltyTier : byte
{
    /// <summary>0 - 499 lifetime points (1.0x earn multiplier).</summary>
    Standard = 0,

    /// <summary>500 - 999 lifetime points (1.2x earn multiplier).</summary>
    Silver = 1,

    /// <summary>1,000 - 1,999 lifetime points (1.5x earn multiplier).</summary>
    Gold = 2,

    /// <summary>2,000+ lifetime points (2.0x earn multiplier).</summary>
    Premium = 3
}

/// <summary>
/// Type of loyalty point ledger entry.
/// </summary>
public enum LoyaltyTransactionType : byte
{
    /// <summary>Points earned from a completed parking payment.</summary>
    Earn = 1,

    /// <summary>Points redeemed into wallet balance or discount voucher.</summary>
    Redeem = 2,

    /// <summary>Points clawed back due to a payment refund.</summary>
    Clawback = 3
}

/// <summary>
/// Lifecycle status of a loyalty discount voucher redeemed from points.
/// </summary>
public enum LoyaltyVoucherStatus : byte
{
    /// <summary>Voucher is active and ready to be applied to a booking.</summary>
    Available = 1,

    /// <summary>Voucher has already been consumed on a booking payment.</summary>
    Used = 2,

    /// <summary>Voucher passed its expiration date without being used.</summary>
    Expired = 3
}
