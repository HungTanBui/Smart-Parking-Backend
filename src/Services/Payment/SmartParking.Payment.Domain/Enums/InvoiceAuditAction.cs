namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Action types tracked in the Invoice Audit Trail.
/// </summary>
public enum InvoiceAuditAction
{
    /// <summary>
    /// Initial payment receipt was generated.
    /// </summary>
    CreateReceipt = 1,

    /// <summary>
    /// VAT invoice was requested and officially issued.
    /// </summary>
    IssueVatInvoice = 2,

    /// <summary>
    /// Receipt HTML was previewed or printed.
    /// </summary>
    ViewReceiptHtml = 3,

    /// <summary>
    /// VAT invoice HTML was previewed or printed.
    /// </summary>
    ViewInvoiceHtml = 4,

    /// <summary>
    /// VAT invoice was cancelled or voided.
    /// </summary>
    CancelInvoice = 5,

    /// <summary>
    /// VAT invoice notification email was resent.
    /// </summary>
    ResendEmail = 6,

    /// <summary>
    /// Payment receipt was cancelled or voided.
    /// </summary>
    CancelReceipt = 7
}

