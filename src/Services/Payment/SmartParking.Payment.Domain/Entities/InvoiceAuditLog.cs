using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Represents an immutable audit log entry tracking actions performed on invoices and receipts.
/// </summary>
public class InvoiceAuditLog
{
    public Guid Id { get; private set; }
    public Guid? InvoiceId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public InvoiceAuditAction Action { get; private set; }
    public Guid? ActorId { get; private set; }
    public string? ActorEmail { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }
    public string? Details { get; private set; }
    public DateTime TimestampUtc { get; private set; }

    private InvoiceAuditLog() { }

    public static InvoiceAuditLog Record(
        InvoiceAuditAction action,
        Guid? invoiceId,
        Guid? paymentId,
        Guid? actorId,
        string? actorEmail,
        string? ipAddress,
        string? userAgent,
        string? details)
    {
        return new InvoiceAuditLog
        {
            Id = Guid.NewGuid(),
            InvoiceId = invoiceId,
            PaymentId = paymentId,
            Action = action,
            ActorId = actorId,
            ActorEmail = actorEmail?.Trim(),
            IpAddress = ipAddress?.Trim(),
            UserAgent = userAgent?.Trim(),
            Details = details?.Trim(),
            TimestampUtc = DateTime.UtcNow
        };
    }
}

