using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.API.DTOs;

/// <summary>
/// Request model for recording an audit trail entry for invoice and receipt actions.
/// </summary>
public class RecordInvoiceAuditRequest
{
    /// <summary>
    /// Type of action performed (e.g. CreateReceipt, IssueVatInvoice, ViewReceiptHtml, ViewInvoiceHtml, CancelInvoice, CancelReceipt).
    /// </summary>
    public InvoiceAuditAction Action { get; set; }

    /// <summary>
    /// Associated payment transaction identifier.
    /// </summary>
    public Guid PaymentId { get; set; }

    /// <summary>
    /// Optional associated VAT invoice identifier.
    /// </summary>
    public Guid? InvoiceId { get; set; }

    /// <summary>
    /// Detailed audit description or contextual payload snapshot.
    /// </summary>
    public string? Details { get; set; }
}

