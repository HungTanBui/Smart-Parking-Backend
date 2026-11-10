using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;

/// <summary>
/// Command to cancel/void an existing payment receipt.
/// </summary>
public record CancelReceiptCommand(
    Guid PaymentId,
    string CancellationReason,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<PaymentReceiptDto>;

