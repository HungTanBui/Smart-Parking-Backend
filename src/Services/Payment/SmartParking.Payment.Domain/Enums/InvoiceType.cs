namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Classifies the recipient type of an electronic VAT invoice.
/// </summary>
public enum InvoiceType
{
    /// <summary>
    /// Full Circular 78 VAT invoice for business/corporate buyers (requires company name, tax code, and address).
    /// </summary>
    Corporate = 1,

    /// <summary>
    /// Simplified retail VAT invoice for individual/walk-in buyers (requires phone and email, optional 12-digit CCCD).
    /// </summary>
    Individual = 2
}
