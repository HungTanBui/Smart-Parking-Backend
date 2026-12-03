using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// Data transfer object for an Invoice Audit Trail entry.
/// </summary>
public record InvoiceAuditLogDto(
    Guid Id,
    Guid? InvoiceId,
    Guid? PaymentId,
    InvoiceAuditAction Action,
    string ActionName,
    Guid? ActorId,
    string? ActorEmail,
    string? IpAddress,
    string? UserAgent,
    string? Details,
    DateTime TimestampUtc)
{
    public static InvoiceAuditLogDto FromEntity(InvoiceAuditLog log)
    {
        return new InvoiceAuditLogDto(
            Id: log.Id,
            InvoiceId: log.InvoiceId,
            PaymentId: log.PaymentId,
            Action: log.Action,
            ActionName: log.Action.ToString(),
            ActorId: log.ActorId,
            ActorEmail: log.ActorEmail,
            IpAddress: log.IpAddress,
            UserAgent: log.UserAgent,
            Details: log.Details,
            TimestampUtc: log.TimestampUtc);
    }
}

/// <summary>
/// Paginated container for Invoice Audit Logs.
/// </summary>
public record PagedInvoiceAuditLogsDto(
    IReadOnlyList<InvoiceAuditLogDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

