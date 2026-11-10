using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Repository implementation for PaymentReceipt entities using EF Core.
/// </summary>
public class ReceiptRepository : IReceiptRepository
{
    private readonly PaymentDbContext _context;

    public ReceiptRepository(PaymentDbContext context)
    {
        _context = context;
    }

    public async Task<PaymentReceipt?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentReceipts
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<PaymentReceipt?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentReceipts
            .FirstOrDefaultAsync(r => r.PaymentId == paymentId, cancellationToken);
    }

    public async Task<PaymentReceipt?> GetByReceiptNumberAsync(string receiptNumber, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentReceipts
            .FirstOrDefaultAsync(r => r.ReceiptNumber == receiptNumber, cancellationToken);
    }

    public async Task<int> GetNextSequenceForDateAsync(DateTime dateUtc, CancellationToken cancellationToken = default)
    {
        var startOfDay = dateUtc.Date;
        var endOfDay = startOfDay.AddDays(1);

        var count = await _context.PaymentReceipts
            .CountAsync(r => r.IssuedAtUtc >= startOfDay && r.IssuedAtUtc < endOfDay, cancellationToken);

        return count + 1;
    }

    public async Task AddAsync(PaymentReceipt receipt, CancellationToken cancellationToken = default)
    {
        await _context.PaymentReceipts.AddAsync(receipt, cancellationToken);
    }

    public void Update(PaymentReceipt receipt)
    {
        _context.PaymentReceipts.Update(receipt);
    }
}

