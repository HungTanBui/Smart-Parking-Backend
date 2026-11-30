using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;

/// <summary>
/// Command to resend an issued electronic VAT invoice email to the buyer on record.
/// </summary>
/// <param name="PaymentId">The payment transaction identifier associated with the VAT invoice.</param>
/// <param name="ActorId">Optional authenticated user identifier initiating the resend.</param>
/// <param name="ActorEmail">Optional authenticated actor email for the audit log.</param>
/// <param name="IpAddress">Optional client IP address for the audit log.</param>
/// <param name="UserAgent">Optional client user-agent header for the audit log.</param>
public sealed record ResendVatInvoiceEmailCommand(
    Guid PaymentId,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<VatInvoiceDto>;
