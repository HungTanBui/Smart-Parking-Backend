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

    public async Task<int> GetNextInvoiceNumberSequenceAsync(CancellationToken cancellationToken = default)
    {
        var count = await _context.VatInvoices.CountAsync(cancellationToken);
        return count + 1;
    }

    public async Task AddAsync(VatInvoice invoice, CancellationToken cancellationToken = default)
    {
        await _context.VatInvoices.AddAsync(invoice, cancellationToken);
    }

    public void Update(VatInvoice invoice)
    {
        _context.VatInvoices.Update(invoice);
    }
}

