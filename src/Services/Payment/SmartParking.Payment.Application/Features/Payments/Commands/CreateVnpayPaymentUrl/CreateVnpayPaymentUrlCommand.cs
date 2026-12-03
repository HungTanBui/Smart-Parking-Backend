using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;

/// <summary>
/// Command to create a new payment transaction and generate a VNPAY payment gateway URL.
/// </summary>
public record CreateVnpayPaymentUrlCommand(
    decimal Amount,
    string OrderInfo,
    PaymentType PaymentType = PaymentType.SessionFee,
    string? OrderReferenceId = null,
    Guid? UserId = null,
    string? IpAddress = null,
    string? ReturnUrl = null) : IRequest<CreatePaymentUrlResponseDto>;
