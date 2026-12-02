using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Discount voucher redeemed by a customer using SPACEIN loyalty points.
/// </summary>
public class LoyaltyVoucher
{
    /// <summary>Unique identifier of the redeemed voucher.</summary>
    public Guid Id { get; private set; }

    /// <summary>Associated wallet identifier.</summary>
    public Guid WalletId { get; private set; }

    /// <summary>Owner user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Unique redemption code displayed to the user and entered at checkout.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Display title of the voucher.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Eligibility and usage description.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Fixed discount amount in VND (5,000 / 10,000 / 20,000).</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>Minimum booking subtotal in VND required to apply this voucher.</summary>
    public decimal MinOrderAmount { get; private set; }

    /// <summary>Loyalty points spent to redeem this voucher.</summary>
    public int PointsCost { get; private set; }

    /// <summary>Current lifecycle status of the voucher.</summary>
    public LoyaltyVoucherStatus Status { get; private set; } = LoyaltyVoucherStatus.Available;

    /// <summary>Expiration timestamp (UTC).</summary>
    public DateTime ExpiresAt { get; private set; }

    /// <summary>Timestamp when the voucher was applied to a booking (UTC), if used.</summary>
    public DateTime? UsedAt { get; private set; }

    /// <summary>Optional booking/payment reference code associated with voucher redemption usage.</summary>
    public string? UsedReferenceId { get; private set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>Parent wallet navigation.</summary>
    public Wallet Wallet { get; private set; } = null!;

    private LoyaltyVoucher() { }

    /// <summary>
    /// Creates a new <see cref="LoyaltyVoucher"/> awarded when redeeming loyalty points.
    /// </summary>
    /// <param name="walletId">Wallet ID.</param>
    /// <param name="userId">User ID.</param>
    /// <param name="code">Generated unique voucher code.</param>
    /// <param name="title">Display title.</param>
    /// <param name="description">Description text.</param>
    /// <param name="discountAmount">Fixed VND discount amount.</param>
    /// <param name="minOrderAmount">Minimum order amount in VND.</param>
    /// <param name="pointsCost">Points deducted for this voucher.</param>
    /// <param name="validityDays">Number of days until expiration.</param>
    /// <param name="utcNow">Optional UTC creation timestamp.</param>
    /// <returns>The created <see cref="LoyaltyVoucher"/>.</returns>
    public static LoyaltyVoucher Create(
        Guid walletId,
        Guid userId,
        string code,
        string title,
        string description,
        decimal discountAmount,
        decimal minOrderAmount,
        int pointsCost,
        int validityDays = 30,
        DateTime? utcNow = null)
    {
        if (walletId == Guid.Empty) throw new ArgumentException("WalletId cannot be empty.", nameof(walletId));
        if (userId == Guid.Empty) throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("Voucher code cannot be empty.", nameof(code));
        if (discountAmount <= 0) throw new ArgumentException("Discount amount must be positive.", nameof(discountAmount));
        if (pointsCost <= 0) throw new ArgumentException("Points cost must be positive.", nameof(pointsCost));

        var now = utcNow ?? DateTime.UtcNow;
        return new LoyaltyVoucher
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            Code = code.Trim().ToUpperInvariant(),
            Title = title.Trim(),
            Description = description.Trim(),
            DiscountAmount = discountAmount,
            MinOrderAmount = Math.Max(0m, minOrderAmount),
            PointsCost = pointsCost,
            Status = LoyaltyVoucherStatus.Available,
            CreatedAt = now,
            ExpiresAt = now.AddDays(Math.Max(1, validityDays))
        };
    }

    /// <summary>
    /// Resolves the effective status considering the current UTC time.
    /// </summary>
    /// <param name="utcNow">Current UTC timestamp.</param>
    /// <returns>The effective <see cref="LoyaltyVoucherStatus"/>.</returns>
    public LoyaltyVoucherStatus GetEffectiveStatus(DateTime? utcNow = null)
    {
        if (Status == LoyaltyVoucherStatus.Available && ExpiresAt <= (utcNow ?? DateTime.UtcNow))
        {
            return LoyaltyVoucherStatus.Expired;
        }
        return Status;
    }

    /// <summary>
    /// Marks an active, non-expired voucher as used on a booking checkout.
    /// </summary>
    /// <param name="referenceId">Optional booking or payment identifier.</param>
    /// <param name="utcNow">Optional UTC timestamp.</param>
    /// <exception cref="InvalidOperationException">Thrown when the voucher has already been used, is expired, or is not available.</exception>
    public void MarkAsUsed(string? referenceId = null, DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        if (Status == LoyaltyVoucherStatus.Used)
        {
            throw new InvalidOperationException("Voucher này đã được sử dụng.");
        }

        if (Status == LoyaltyVoucherStatus.Expired || ExpiresAt <= now)
        {
            Status = LoyaltyVoucherStatus.Expired;
            throw new InvalidOperationException("Voucher đã hết hạn sử dụng.");
        }

        if (Status != LoyaltyVoucherStatus.Available)
        {
            throw new InvalidOperationException("Voucher không ở trạng thái khả dụng.");
        }

        Status = LoyaltyVoucherStatus.Used;
        UsedAt = now;
        UsedReferenceId = string.IsNullOrWhiteSpace(referenceId) ? null : referenceId.Trim();
    }
}
