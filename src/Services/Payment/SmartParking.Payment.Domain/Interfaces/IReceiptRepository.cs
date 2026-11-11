using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Domain.Interfaces;

/// <summary>
/// Repository interface for Payment Receipts.
/// </summary>
public interface IReceiptRepository
{
    Task<PaymentReceipt?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PaymentReceipt?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default);
    Task<PaymentReceipt?> GetByReceiptNumberAsync(string receiptNumber, CancellationToken cancellationToken = default);
    Task<int> GetNextSequenceForDateAsync(DateTime dateUtc, CancellationToken cancellationToken = default);
    Task AddAsync(PaymentReceipt receipt, CancellationToken cancellationToken = default);
    void Update(PaymentReceipt receipt);
}

