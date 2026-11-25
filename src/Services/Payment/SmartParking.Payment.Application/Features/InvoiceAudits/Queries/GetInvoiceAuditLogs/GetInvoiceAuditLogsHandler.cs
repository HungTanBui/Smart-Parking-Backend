using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;

/// <summary>
/// Handler for retrieving paginated audit trail logs.
/// </summary>
public class GetInvoiceAuditLogsHandler : IRequestHandler<GetInvoiceAuditLogsQuery, PagedInvoiceAuditLogsDto>
{
    private readonly IInvoiceAuditLogRepository _auditLogRepository;

    public GetInvoiceAuditLogsHandler(IInvoiceAuditLogRepository auditLogRepository)
    {
        _auditLogRepository = auditLogRepository;
    }

    public async Task<PagedInvoiceAuditLogsDto> Handle(GetInvoiceAuditLogsQuery request, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _auditLogRepository.GetPagedAsync(
            request.PaymentId,
            request.FromUtc,
            request.ToUtc,
            request.Page,
            request.PageSize,
            cancellationToken);

        var dtos = items.Select(InvoiceAuditLogDto.FromEntity).ToList();

        return new PagedInvoiceAuditLogsDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: request.Page,
            PageSize: request.PageSize);
    }
}

