using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Domain.Interfaces;

/// <summary>
/// Repository interface for immutable invoice audit trail logs.
/// </summary>
public interface IInvoiceAuditLogRepository
{
    Task AddAsync(InvoiceAuditLog log, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InvoiceAuditLog>> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InvoiceAuditLog>> GetByInvoiceIdAsync(Guid invoiceId, CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<InvoiceAuditLog> Items, int TotalCount)> GetPagedAsync(
        Guid? paymentId,
        DateTime? fromUtc,
        DateTime? toUtc,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}

