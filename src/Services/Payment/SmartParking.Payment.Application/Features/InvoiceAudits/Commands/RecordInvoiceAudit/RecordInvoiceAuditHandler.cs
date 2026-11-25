using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;

/// <summary>
/// Handler for explicitly recording an invoice audit trail log.
/// </summary>
public class RecordInvoiceAuditHandler : IRequestHandler<RecordInvoiceAuditCommand, InvoiceAuditLogDto>
{
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<RecordInvoiceAuditHandler> _logger;

    public RecordInvoiceAuditHandler(
        IInvoiceAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<RecordInvoiceAuditHandler> logger)
    {
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<InvoiceAuditLogDto> Handle(RecordInvoiceAuditCommand request, CancellationToken cancellationToken)
    {
        var log = InvoiceAuditLog.Record(
            action: request.Action,
            invoiceId: request.InvoiceId,
            paymentId: request.PaymentId,
            actorId: request.ActorId,
            actorEmail: request.ActorEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: request.Details ?? $"Action {request.Action} recorded for payment {request.PaymentId}");

        await _auditLogRepository.AddAsync(log, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Recorded InvoiceAuditLog {Action} for PaymentId {PaymentId}", request.Action, request.PaymentId);
        return InvoiceAuditLogDto.FromEntity(log);
    }
}

