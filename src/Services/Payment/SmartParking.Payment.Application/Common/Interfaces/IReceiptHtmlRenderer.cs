using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service interface for rendering printable HTML receipts.
/// </summary>
public interface IReceiptHtmlRenderer
{
    /// <summary>
    /// Generates full semantic HTML5 string for a payment receipt formatted for 80mm thermal printing and responsive screens.
    /// </summary>
    /// <param name="receipt">Receipt domain entity.</param>
    /// <param name="transaction">Associated payment transaction.</param>
    /// <returns>HTML string document.</returns>
    string RenderReceiptHtml(PaymentReceipt receipt, PaymentTransaction transaction);
}

