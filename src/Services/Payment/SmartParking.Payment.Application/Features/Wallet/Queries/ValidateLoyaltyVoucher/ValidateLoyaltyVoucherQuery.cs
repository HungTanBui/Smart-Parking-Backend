using MediatR;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.ValidateLoyaltyVoucher;

/// <summary>
/// Query to validate a customer's redeemed loyalty voucher against a booking subtotal.
/// </summary>
/// <param name="UserId">Owner user identifier.</param>
/// <param name="Code">Voucher code.</param>
/// <param name="OrderAmountVnd">Gross booking subtotal in VND before discount.</param>
public sealed record ValidateLoyaltyVoucherQuery(
    Guid UserId,
    string Code,
    long OrderAmountVnd) : IRequest<ValidateLoyaltyVoucherResult>;

/// <summary>
/// Validation outcome for a loyalty voucher check.
/// </summary>
/// <param name="Valid">True when the voucher can be applied.</param>
/// <param name="DiscountAmount">Discount amount in VND (capped at <c>OrderAmountVnd</c>).</param>
/// <param name="Message">Optional error description when invalid.</param>
public sealed record ValidateLoyaltyVoucherResult(
    bool Valid,
    long DiscountAmount,
    string Message = "");

/// <summary>
/// Handles validating loyalty voucher eligibility for internal gRPC callers (Booking Service).
/// </summary>
public class ValidateLoyaltyVoucherQueryHandler : IRequestHandler<ValidateLoyaltyVoucherQuery, ValidateLoyaltyVoucherResult>
{
    private readonly ILoyaltyRepository _loyaltyRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="ValidateLoyaltyVoucherQueryHandler"/>.
    /// </summary>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    public ValidateLoyaltyVoucherQueryHandler(ILoyaltyRepository loyaltyRepository)
    {
        _loyaltyRepository = loyaltyRepository;
    }

    /// <summary>
    /// Verifies voucher ownership, status, expiry, and minimum order threshold.
    /// </summary>
    /// <param name="request">Validation query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Validation result.</returns>
    public async Task<ValidateLoyaltyVoucherResult> Handle(ValidateLoyaltyVoucherQuery request, CancellationToken cancellationToken)
    {
        if (request.UserId == Guid.Empty || string.IsNullOrWhiteSpace(request.Code))
        {
            return new ValidateLoyaltyVoucherResult(false, 0, "Mã voucher không hợp lệ.");
        }

        var voucher = await _loyaltyRepository.GetVoucherByCodeAsync(request.UserId, request.Code, cancellationToken);
        if (voucher == null)
        {
            return new ValidateLoyaltyVoucherResult(false, 0, $"Mã voucher \"{request.Code.Trim()}\" không tồn tại trong tài khoản của bạn.");
        }

        var status = voucher.GetEffectiveStatus();
        if (status == LoyaltyVoucherStatus.Used)
        {
            return new ValidateLoyaltyVoucherResult(false, 0, "Voucher này đã được sử dụng.");
        }

        if (status == LoyaltyVoucherStatus.Expired)
        {
            return new ValidateLoyaltyVoucherResult(false, 0, "Voucher này đã hết hạn sử dụng.");
        }

        if (request.OrderAmountVnd < voucher.MinOrderAmount)
        {
            return new ValidateLoyaltyVoucherResult(
                false,
                0,
                $"Áp dụng cho đơn từ {voucher.MinOrderAmount:N0} VND.");
        }

        var discount = Math.Min(Math.Max(0, request.OrderAmountVnd), (long)Math.Round(voucher.DiscountAmount, 0, MidpointRounding.AwayFromZero));
        return new ValidateLoyaltyVoucherResult(true, discount);
    }
}
