using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;

/// <summary>
/// Command to create a new payment transaction and generate a PayOS checkout URL and VietQR code.
/// </summary>
public record CreatePayosPaymentUrlCommand(
    decimal Amount,
    string OrderInfo,
    PaymentType PaymentType = PaymentType.SessionFee,
    string? OrderReferenceId = null,
    Guid? UserId = null,
    string? ReturnUrl = null,
    string? CancelUrl = null,
    string? BuyerName = null,
    string? BuyerEmail = null,
    string? BuyerPhone = null) : IRequest<CreatePayosPaymentUrlResponseDto>;
