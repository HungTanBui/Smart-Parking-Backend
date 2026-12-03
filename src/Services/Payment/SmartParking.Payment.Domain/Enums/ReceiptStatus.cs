namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Execution status of a payment receipt.
/// </summary>
public enum ReceiptStatus
{
    /// <summary>
    /// Receipt has been issued successfully.
    /// </summary>
    Issued = 1,

    /// <summary>
    /// Receipt was cancelled due to refund or transaction void.
    /// </summary>
    Cancelled = 2
}

