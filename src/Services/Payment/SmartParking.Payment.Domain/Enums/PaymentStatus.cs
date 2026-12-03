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
    /// Transaction is currently being processed by the payment provider or message bus.
    /// </summary>
    Processing = 1,

    /// <summary>
    /// Payment was successfully processed and confirmed.
    /// </summary>
    Completed = 2,

    /// <summary>
    /// Alias for Completed per MassTransit/Microsoft naming conventions.
    /// </summary>
    Success = 2,

    /// <summary>
    /// Payment failed due to user cancellation, insufficient funds, or gateway errors.
    /// </summary>
    Failed = 3,

    /// <summary>
    /// Transaction was cancelled by user or cancelled due to network loss after retry.
    /// </summary>
    Cancelled = 4,

    /// <summary>
    /// Alias for Cancelled.
    /// </summary>
    Canceled = 4,

    /// <summary>
    /// Transaction expired before completion (e.g., after 15 minutes of inactivity).
    /// </summary>
    Expired = 5
}
