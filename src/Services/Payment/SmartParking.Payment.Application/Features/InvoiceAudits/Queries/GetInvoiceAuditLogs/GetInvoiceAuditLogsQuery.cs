using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;

/// <summary>
/// Query to retrieve paginated invoice and receipt audit trail logs with optional filters.
/// </summary>
public record GetInvoiceAuditLogsQuery(
    Guid? PaymentId = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedInvoiceAuditLogsDto>;

