using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;

/// <summary>
/// Command to explicitly record an audit trail entry for invoice and receipt actions.
/// </summary>
public record RecordInvoiceAuditCommand(
    InvoiceAuditAction Action,
    Guid PaymentId,
    Guid? InvoiceId = null,
    string? Details = null,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<InvoiceAuditLogDto>;

