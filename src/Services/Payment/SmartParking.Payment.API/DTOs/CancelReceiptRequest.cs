namespace SmartParking.Payment.API.DTOs;

/// <summary>
/// Request model for cancelling or voiding an issued payment receipt.
/// </summary>
public class CancelReceiptRequest
{
    /// <summary>
    /// Explicit justification or business reason for cancelling the receipt.
    /// </summary>
    public string CancellationReason { get; set; } = string.Empty;
}

