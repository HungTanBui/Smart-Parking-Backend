using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Common;

/// <summary>
/// Evaluates system promo vouchers and user-redeemed loyalty vouchers on reservation creation so
/// the discounted total is verified server-side and honored by Payment and History views.
/// </summary>
public static class ReservationVoucherEvaluator
{
    private static readonly string[] UndergroundLotKeywords =
    [
        "ngầm c",
        "ngam c",
        "underground",
        "ham-c",
        "lot-underground",
        "le duan",
        "lê duẩn"
    ];

    /// <summary>
    /// Validates <paramref name="voucherCode"/> and returns the approved VND discount and normalized voucher code.
    /// </summary>
    /// <param name="userId">Customer user ID.</param>
    /// <param name="voucherCode">Submitted voucher code (optional).</param>
    /// <param name="originalAmount">Gross subtotal in VND before discount.</param>
    /// <param name="parkingLotName">Lot name used for lot-scoped vouchers.</param>
    /// <param name="paymentMethod">Selected payment method (<c>wallet</c>, <c>payos</c>, <c>vnpay</c>).</param>
    /// <param name="paymentClient">Optional Payment Service client for redeemed loyalty vouchers.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Normalized voucher code and VND discount amount.</returns>
    public static async Task<(string? Code, long DiscountAmount)> EvaluateAsync(
        Guid userId,
        string? voucherCode,
        long originalAmount,
        string? parkingLotName,
        string? paymentMethod,
        IPaymentStatusClient? paymentClient,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(voucherCode) || originalAmount <= 0)
        {
            return (null, 0);
        }

        var code = voucherCode.Trim().ToUpperInvariant();

        if (code == "SPACEIN20K")
        {
            if (originalAmount < 40_000)
            {
                throw new BusinessRuleException("Mã SPACEIN20K chỉ áp dụng cho đơn từ 40.000 VND.", ErrorCodes.CODE_BAD_REQUEST);
            }

            return (code, Math.Min(originalAmount, 20_000));
        }

        if (code == "HAMC50")
        {
            var lotText = (parkingLotName ?? string.Empty).ToLowerInvariant();
            if (!UndergroundLotKeywords.Any(lotText.Contains))
            {
                throw new BusinessRuleException("Mã HAMC50 chỉ áp dụng tại Bãi xe ngầm C (Lê Duẩn).", ErrorCodes.CODE_BAD_REQUEST);
            }

            var rawDiscount = (long)Math.Round(originalAmount * 0.5m, 0, MidpointRounding.AwayFromZero);
            return (code, Math.Min(originalAmount, Math.Min(30_000, Math.Max(0, rawDiscount))));
        }

        if (code == "VNPAY5K")
        {
            if (!string.IsNullOrWhiteSpace(paymentMethod) &&
                !string.Equals(paymentMethod.Trim(), "wallet", StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessRuleException("Mã VNPAY5K chỉ áp dụng khi thanh toán bằng Ví SPACEIN.", ErrorCodes.CODE_BAD_REQUEST);
            }

            return (code, Math.Min(originalAmount, 5_000));
        }

        if (code.StartsWith("SP5K-", StringComparison.OrdinalIgnoreCase)
            || code.StartsWith("SP10K-", StringComparison.OrdinalIgnoreCase)
            || code.StartsWith("SP20K-", StringComparison.OrdinalIgnoreCase))
        {
            if (paymentClient == null)
            {
                throw new BusinessRuleException("Không thể xác thực voucher điểm thưởng lúc này.", ErrorCodes.CODE_BAD_REQUEST);
            }

            var (valid, discount, message) = await paymentClient.ValidateLoyaltyVoucherAsync(
                userId,
                code,
                originalAmount,
                cancellationToken);

            if (!valid)
            {
                throw new BusinessRuleException(
                    string.IsNullOrWhiteSpace(message) ? "Voucher không hợp lệ hoặc chưa đủ điều kiện áp dụng." : message,
                    ErrorCodes.CODE_BAD_REQUEST);
            }

            return (code, Math.Min(originalAmount, Math.Max(0, discount)));
        }

        throw new BusinessRuleException($"Mã voucher \"{code}\" không tồn tại hoặc không hợp lệ.", ErrorCodes.CODE_BAD_REQUEST);
    }
}
