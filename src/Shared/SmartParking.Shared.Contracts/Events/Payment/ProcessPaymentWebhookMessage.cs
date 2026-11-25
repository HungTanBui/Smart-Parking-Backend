namespace SmartParking.Shared.Contracts.Events.Payment;

/// <summary>
/// Message dispatched internally to MassTransit queue to process incoming payment gateway webhook asynchronously.
/// </summary>
/// <param name="Gateway">Payment gateway provider (PayOs, Vnpay).</param>
/// <param name="PayloadJson">Serialized webhook payload body or query dictionary.</param>
/// <param name="ReceivedAtUtc">Timestamp when webhook was accepted by API.</param>
public record ProcessPaymentWebhookMessage(
    string Gateway,
    string PayloadJson,
    DateTime ReceivedAtUtc);

