namespace SmartParking.Payment.API.DTOs;

/// <summary>
/// Request model for issuing a Vietnamese Value-Added Tax (VAT) invoice for a completed payment.
/// </summary>
public class CreateVatInvoiceRequest
{
    /// <summary>
    /// Legal company name of the buyer organization or personal entity.
    /// </summary>
    public string BuyerCompanyName { get; set; } = string.Empty;

    /// <summary>
    /// Buyer's official tax identification number (MST: 10 or 13 digits).
    /// </summary>
    public string BuyerTaxCode { get; set; } = string.Empty;

    /// <summary>
    /// Registered official business address of the buyer.
    /// </summary>
    public string BuyerAddress { get; set; } = string.Empty;

    /// <summary>
    /// Recipient email address for electronic invoice delivery.
    /// </summary>
    public string BuyerEmail { get; set; } = string.Empty;

    /// <summary>
    /// Contact representative person name (optional).
    /// </summary>
    public string? BuyerName { get; set; }

    /// <summary>
    /// Value-added tax rate (optional, e.g. 0.08 for 8% or 0.10 for 10%). If omitted, defaults to 0.08.
    /// </summary>
    public decimal? VatRate { get; set; }
}

