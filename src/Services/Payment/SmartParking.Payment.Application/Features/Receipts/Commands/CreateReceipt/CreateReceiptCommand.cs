using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;

/// <summary>
/// Command to explicitly issue a payment receipt for a completed payment transaction.
/// </summary>
public record CreateReceiptCommand(
    Guid PaymentId,
    string? PayerName = null,
    string? LicensePlate = null,
    string? ParkingLotName = null,
    string? Notes = null,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<PaymentReceiptDto>;

