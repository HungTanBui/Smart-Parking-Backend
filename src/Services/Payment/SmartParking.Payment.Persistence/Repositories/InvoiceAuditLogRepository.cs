using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Repository implementation for immutable InvoiceAuditLog entities using EF Core.
/// </summary>
public class InvoiceAuditLogRepository : IInvoiceAuditLogRepository
{
    private readonly PaymentDbContext _context;

    public InvoiceAuditLogRepository(PaymentDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(InvoiceAuditLog log, CancellationToken cancellationToken = default)
    {
        await _context.InvoiceAuditLogs.AddAsync(log, cancellationToken);
    }

    public async Task<IReadOnlyList<InvoiceAuditLog>> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
    {
        return await _context.InvoiceAuditLogs
            .Where(x => x.PaymentId == paymentId)
            .OrderByDescending(x => x.TimestampUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InvoiceAuditLog>> GetByInvoiceIdAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        return await _context.InvoiceAuditLogs
            .Where(x => x.InvoiceId == invoiceId)
            .OrderByDescending(x => x.TimestampUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<InvoiceAuditLog> Items, int TotalCount)> GetPagedAsync(
        Guid? paymentId,
        DateTime? fromUtc,
        DateTime? toUtc,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.InvoiceAuditLogs.AsQueryable();

        if (paymentId.HasValue && paymentId.Value != Guid.Empty)
        {
            query = query.Where(x => x.PaymentId == paymentId.Value);
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(x => x.TimestampUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(x => x.TimestampUtc <= toUtc.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var pageNumber = page < 1 ? 1 : page;
        var validPageSize = pageSize < 1 ? 20 : pageSize;

        var items = await query
            .OrderByDescending(x => x.TimestampUtc)
            .Skip((pageNumber - 1) * validPageSize)
            .Take(validPageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}

