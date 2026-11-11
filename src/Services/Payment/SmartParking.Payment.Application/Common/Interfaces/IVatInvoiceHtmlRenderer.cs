using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service interface for rendering official Vietnamese electronic VAT Invoices in HTML format.
/// </summary>
public interface IVatInvoiceHtmlRenderer
{
    /// <summary>
    /// Generates full semantic HTML5 string for an official VAT Invoice formatted according to Circular 78/2021/TT-BTC.
    /// </summary>
    /// <param name="invoice">VAT Invoice domain entity.</param>
    /// <param name="transaction">Associated payment transaction.</param>
    /// <returns>HTML string document.</returns>
    string RenderVatInvoiceHtml(VatInvoice invoice, PaymentTransaction transaction);
}

