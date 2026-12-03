using System.Text.Json.Serialization;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.API.DTOs;

/// <summary>
/// Request model for issuing a Vietnamese Value-Added Tax (VAT) invoice for a completed service payment.
/// Supports both Corporate (B2B) and Individual/Retail (B2C) classifications.
/// </summary>
public class CreateVatInvoiceRequest
{
    /// <summary>
    /// Invoice recipient classification: <c>Corporate</c> (default) or <c>Individual</c>.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public InvoiceType InvoiceType { get; set; } = InvoiceType.Corporate;

    /// <summary>
    /// Legal company name of the buyer organization (required for Corporate invoices).
    /// </summary>
    public string? BuyerCompanyName { get; set; }

    /// <summary>
    /// Buyer's official tax identification number (MST: 10 or 13 digits; required for Corporate invoices).
    /// </summary>
    public string? BuyerTaxCode { get; set; }

    /// <summary>
    /// Registered official business address of the buyer (required for Corporate invoices).
    /// </summary>
    public string? BuyerAddress { get; set; }

    /// <summary>
    /// Recipient email address for electronic invoice delivery (always required).
    /// </summary>
    public string BuyerEmail { get; set; } = string.Empty;

    /// <summary>
    /// Buyer full name or contact representative name (optional).
    /// </summary>
    public string? BuyerName { get; set; }

    /// <summary>
    /// Buyer contact phone number (required for Individual invoices, optional for Corporate invoices).
    /// </summary>
    public string? BuyerPhone { get; set; }

    /// <summary>
    /// Optional 12-digit Vietnamese citizen ID (CCCD) for business travel reimbursement.
    /// </summary>
    public string? BuyerCitizenId { get; set; }
}
