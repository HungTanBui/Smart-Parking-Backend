using MediatR;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;

/// <summary>
/// Command to process an asynchronous Server-to-Server webhook notification from PayOS.
/// </summary>
public record ProcessPayosWebhookCommand(PayosWebhookPayload Payload) : IRequest<PayosWebhookResponseDto>;
