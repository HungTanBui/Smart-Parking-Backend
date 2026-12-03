using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Application.Common.Services;

/// <summary>
/// Validates Payment Service evidence before a reservation or subscription order is marked confirmed/paid.
/// </summary>
public static class PaymentEvidenceVerifier
{
    /// <summary>
    /// Ensures the payment returned by Payment Service is completed, matches the expected payment category and exact amount,
    /// and (when specified) matches the expected payment transaction ID.
    /// </summary>
    /// <param name="payment">Payment status evidence fetched from Payment Service.</param>
    /// <param name="expectedAmount">Expected payable amount in VND.</param>
    /// <param name="expectedPaymentType">Expected payment category (e.g., BookingDeposit or MonthlySubscription).</param>
    /// <param name="expectedPaymentTransactionId">Optional specific payment transaction ID to verify against.</param>
    /// <returns>The verified payment transaction ID if available.</returns>
    public static Guid? VerifyCompletedPayment(
        PaymentStatusInfo? payment,
        long expectedAmount,
        string expectedPaymentType,
        Guid? expectedPaymentTransactionId = null)
    {
        if (payment == null || !payment.IsCompleted)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_NOT_COMPLETED, ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
        }

        if (!string.IsNullOrWhiteSpace(payment.PaymentType) &&
            !string.Equals(payment.PaymentType, expectedPaymentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_NOT_COMPLETED, ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
        }

        if (payment.Amount != expectedAmount)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_AMOUNT_MISMATCH, ErrorCodes.CODE_PAYMENT_AMOUNT_MISMATCH);
        }

        if (expectedPaymentTransactionId.HasValue &&
            payment.PaymentId.HasValue &&
            payment.PaymentId.Value != expectedPaymentTransactionId.Value)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_NOT_COMPLETED, ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
        }

        return payment.PaymentId ?? expectedPaymentTransactionId;
    }
}
