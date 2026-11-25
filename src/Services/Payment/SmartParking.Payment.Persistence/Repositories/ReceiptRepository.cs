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

    /// <summary>
    /// Atomically allocates the next payment receipt sequence number using the SQL Server sequence.
    /// </summary>
    /// <param name="dateUtc">UTC issuance date context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Next positive sequential integer.</returns>
    public Task<int> GetNextSequenceForDateAsync(DateTime dateUtc, CancellationToken cancellationToken = default) =>
        SequenceHelper.GetNextSequenceAsync(
            _context,
            "PaymentReceiptNumberSeq",
            async () =>
            {
                var startOfDay = dateUtc.Date;
                var endOfDay = startOfDay.AddDays(1);
                return await _context.PaymentReceipts
                    .CountAsync(r => r.IssuedAtUtc >= startOfDay && r.IssuedAtUtc < endOfDay, cancellationToken) + 1;
            },
            cancellationToken);

    public async Task AddAsync(PaymentReceipt receipt, CancellationToken cancellationToken = default)
    {
        await _context.PaymentReceipts.AddAsync(receipt, cancellationToken);
    }

    public void Update(PaymentReceipt receipt)
    {
        _context.PaymentReceipts.Update(receipt);
    }
}

