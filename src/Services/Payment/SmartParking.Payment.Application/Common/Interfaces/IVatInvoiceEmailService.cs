using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service interface for dispatching electronic VAT invoices via email.
/// </summary>
public interface IVatInvoiceEmailService
{
    /// <summary>
    /// Sends an electronic VAT invoice email to the buyer with embedded HTML and online portal link.
    /// </summary>
    /// <param name="invoice">The issued VAT invoice entity.</param>
    /// <param name="htmlContent">The rendered HTML body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendVatInvoiceEmailAsync(VatInvoice invoice, string htmlContent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends an electronic payment receipt email to the customer.
    /// </summary>
    /// <param name="receipt">The issued receipt entity.</param>
    /// <param name="toEmail">Target recipient email address.</param>
    /// <param name="htmlContent">The rendered HTML body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendReceiptEmailAsync(PaymentReceipt receipt, string toEmail, string htmlContent, CancellationToken cancellationToken = default);
}

