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

/// <summary>
/// Request payload to generate a PayOS VietQR payment URL.
/// </summary>
public class CreatePayosPaymentRequest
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

    /// <summary>
    /// Optional custom client cancel URL.
    /// </summary>
    public string? CancelUrl { get; set; }

    /// <summary>
    /// Optional buyer name.
    /// </summary>
    public string? BuyerName { get; set; }

    /// <summary>
    /// Optional buyer email.
    /// </summary>
    public string? BuyerEmail { get; set; }

    /// <summary>
    /// Optional buyer phone number.
    /// </summary>
    public string? BuyerPhone { get; set; }
}

/// <summary>
/// Request payload to generate a debt settlement payment link.
/// </summary>
public class CreateDebtPaymentRequest
{
    /// <summary>
    /// Identifier of the unpaid parking session.
    /// </summary>
    public string SessionId { get; set; } = string.Empty;

    /// <summary>
    /// License plate of the debtor vehicle.
    /// </summary>
    public string LicensePlate { get; set; } = string.Empty;

    /// <summary>
    /// Amount to settle in VND.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Payment method: PayOs (VietQR) or Vnpay.
    /// </summary>
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.PayOs;

    /// <summary>
    /// Optional order info / note.
    /// </summary>
    public string? OrderInfo { get; set; }

    /// <summary>
    /// Optional custom return URL.
    /// </summary>
    public string? ReturnUrl { get; set; }

    /// <summary>
    /// Optional custom cancel URL.
    /// </summary>
    public string? CancelUrl { get; set; }
}
