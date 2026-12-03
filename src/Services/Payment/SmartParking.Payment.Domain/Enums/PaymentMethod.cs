namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Specifies the payment method used for the transaction.
/// </summary>
public enum PaymentMethod
{
    /// <summary>
    /// VNPAY online payment gateway (Cards, QR, Banking).
    /// </summary>
    Vnpay = 1,

    /// <summary>
    /// Direct cash payment at parking gate/counter.
    /// </summary>
    Cash = 2,

    /// <summary>
    /// Deducted directly from user prepaid balance.
    /// </summary>
    Wallet = 3,

    /// <summary>
    /// PayOS payment gateway (Open banking QR, VietQR).
    /// </summary>
    PayOs = 4
}
