using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.API.DTOs;

/// <summary>
/// Request payload to generate a VNPAY payment URL.
/// </summary>
public class CreateVnpayPaymentRequest
{
    /// <summary>
    /// Amount to pay in VND.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Description or summary of the payment transaction.
    /// </summary>
    public string OrderInfo { get; set; } = string.Empty;

    /// <summary>
    /// Type/category of payment (SessionFee, MonthlySubscription, WalletTopup).
    /// </summary>
    public PaymentType PaymentType { get; set; } = PaymentType.SessionFee;

    /// <summary>
    /// Associated entity reference ID (e.g. SessionId, BookingId, SubscriptionId).
    /// </summary>
    public string? OrderReferenceId { get; set; }

    /// <summary>
    /// Optional custom client return URL.
    /// </summary>
    public string? ReturnUrl { get; set; }
}

