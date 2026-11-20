using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Repository implementation for electronic VAT Invoices using EF Core.
/// </summary>
public class VatInvoiceRepository : IVatInvoiceRepository
{
    private readonly PaymentDbContext _context;

    public VatInvoiceRepository(PaymentDbContext context)
    {
        _context = context;
    }

    public async Task<VatInvoice?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.VatInvoices
            .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);
    }

    public async Task<VatInvoice?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        return await _context.VatInvoices
            .FirstOrDefaultAsync(v => v.PaymentId == paymentId, cancellationToken);
    }

    public async Task<VatInvoice?> GetByInvoiceNumberAsync(string invoiceNumber, CancellationToken cancellationToken = default)
    {
        return await _context.VatInvoices
            .FirstOrDefaultAsync(v => v.InvoiceNumber == invoiceNumber, cancellationToken);
    }

    /// <summary>
    /// Atomically allocates the next sequential VAT invoice number using the SQL Server sequence.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Next positive sequential integer.</returns>
    public Task<int> GetNextInvoiceNumberSequenceAsync(CancellationToken cancellationToken = default) =>
        SequenceHelper.GetNextSequenceAsync(
            _context,
            "VatInvoiceNumberSeq",
            async () => await _context.VatInvoices.CountAsync(cancellationToken) + 1,
            cancellationToken);

    public async Task AddAsync(VatInvoice invoice, CancellationToken cancellationToken = default)
    {
        await _context.VatInvoices.AddAsync(invoice, cancellationToken);
    }

    public void Update(VatInvoice invoice)
    {
        _context.VatInvoices.Update(invoice);
    }
}

