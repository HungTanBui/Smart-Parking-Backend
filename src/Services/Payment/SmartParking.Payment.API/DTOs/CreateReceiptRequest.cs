namespace SmartParking.Payment.API.DTOs;

/// <summary>
/// Request model for explicitly issuing a payment receipt.
/// </summary>
public class CreateReceiptRequest
{
    /// <summary>
    /// Full name of the paying individual or organization (optional).
    /// </summary>
    public string? PayerName { get; set; }

    /// <summary>
    /// Vehicle license plate associated with the parking transaction (optional).
    /// </summary>
    public string? LicensePlate { get; set; }

    /// <summary>
    /// Name of the parking facility where the session took place (optional).
    /// </summary>
    public string? ParkingLotName { get; set; }

    /// <summary>
    /// Custom notes or memo for the receipt (optional).
    /// </summary>
    public string? Notes { get; set; }
}

