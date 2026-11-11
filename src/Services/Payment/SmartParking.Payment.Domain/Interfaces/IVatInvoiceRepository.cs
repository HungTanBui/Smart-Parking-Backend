using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Domain.Interfaces;

/// <summary>
/// Repository interface for electronic VAT Invoices.
/// </summary>
public interface IVatInvoiceRepository
{
    Task<VatInvoice?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<VatInvoice?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default);
    Task<VatInvoice?> GetByInvoiceNumberAsync(string invoiceNumber, CancellationToken cancellationToken = default);
    Task<int> GetNextInvoiceNumberSequenceAsync(CancellationToken cancellationToken = default);
    Task AddAsync(VatInvoice invoice, CancellationToken cancellationToken = default);
    void Update(VatInvoice invoice);
}

