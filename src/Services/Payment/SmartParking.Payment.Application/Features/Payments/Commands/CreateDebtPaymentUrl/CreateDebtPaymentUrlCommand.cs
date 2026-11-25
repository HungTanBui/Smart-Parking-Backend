using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;

/// <summary>
/// Command to initiate a debt settlement payment via PayOS or VNPay for an unpaid parking session.
/// </summary>
public record CreateDebtPaymentUrlCommand(
    string SessionId,
    string LicensePlate,
    decimal Amount,
    PaymentMethod PaymentMethod,
    string? OrderInfo = null,
    string? ReturnUrl = null,
    string? CancelUrl = null,
    Guid? UserId = null,
    string? IpAddress = null) : IRequest<CreateDebtPaymentUrlResponseDto>;

