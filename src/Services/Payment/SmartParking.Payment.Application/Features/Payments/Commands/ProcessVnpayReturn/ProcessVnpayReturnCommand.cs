using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;

/// <summary>
/// Command to process customer browser redirect return from VNPAY.
/// </summary>
public record ProcessVnpayReturnCommand(IDictionary<string, string> QueryParameters) : IRequest<PaymentTransactionDto?>;
