using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;

/// <summary>
/// Command to process an asynchronous Server-to-Server Instant Payment Notification (IPN) webhook from VNPAY.
/// </summary>
public record ProcessVnpayIpnCommand(IDictionary<string, string> QueryParameters) : IRequest<VnpayIpnResponseDto>;
