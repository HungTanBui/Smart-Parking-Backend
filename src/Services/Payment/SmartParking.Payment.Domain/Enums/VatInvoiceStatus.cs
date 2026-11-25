namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Status of an electronic VAT Invoice.
/// </summary>
public enum VatInvoiceStatus
{
    /// <summary>
    /// Invoice is in draft mode.
    /// </summary>
    Draft = 1,

    /// <summary>
    /// Invoice has been officially issued with an invoice number.
    /// </summary>
    Issued = 2,

    /// <summary>
    /// Invoice was cancelled.
    /// </summary>
    Cancelled = 3
}

