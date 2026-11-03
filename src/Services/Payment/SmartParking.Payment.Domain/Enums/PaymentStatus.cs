namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Represents the execution status of a payment transaction.
/// </summary>
public enum PaymentStatus
{
    /// <summary>
    /// Transaction created and awaiting user interaction on payment gateway.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Transaction is currently being processed by the payment provider.
    /// </summary>
    Processing = 1,

    /// <summary>
    /// Payment was successfully processed and confirmed.
    /// </summary>
    Completed = 2,

    /// <summary>
    /// Payment failed due to user cancellation, insufficient funds, or gateway errors.
    /// </summary>
    Failed = 3,

    /// <summary>
    /// Transaction was cancelled by user or expired before completion.
    /// </summary>
    Cancelled = 4
}

